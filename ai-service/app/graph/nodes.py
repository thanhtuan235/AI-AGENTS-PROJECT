import json
import re
import unicodedata
from typing import Literal, Optional, Dict, Any
from pydantic import BaseModel, Field
from langchain_core.messages import SystemMessage, HumanMessage, AIMessage, BaseMessage
from langchain_core.output_parsers import JsonOutputParser
from langchain_core.runnables import RunnableConfig
from app.core.security import UserContext

from app.llm import get_llm
from app.graph.state import NodeState
from app.config import settings
from app.clients import get_backend_client, ToolResult
from app.embedding import embed_query

# ==========================================
# Define output schema
# ==========================================

ToolNameType = Literal[
    "search_documents",    
    "get_request_status",  
    "create_request",       
    "get_form_template",   
    "list_my_requests",    
    "cancel_request",     
    "get_workflow_steps",  
    "chitchat",           
    "unknown"
]

class IntentToolCall(BaseModel):
    tool_name: ToolNameType = Field(
        description="Tên công cụ/hành động tương ứng khớp chính xác với Tool Contract"
    )
    # Args for get_request_status, cancel_request, get_workflow_steps
    request_id: Optional[int] = Field(
        default=None,
        description="Mã số ID của request (kiểu số nguyên int) nếu câu hỏi nhắc đến đơn cụ thể"
    )
    # Args for search_documents
    query: Optional[str] = Field(
        default=None,
        description="TỪ KHÓA TÌM KIẾM NGẮN GỌN (ví dụ: 'nghỉ phép', 'mua màn hình', 'công tác'), không truyền cả câu hỏi dài"
    )
    # Args for create_request / get_form_template
    request_type: Optional[Literal["Leave", "Purchase", "RoomBooking"]] = Field(
        default=None,
        description="Loại yêu cầu: 'Leave' (nghỉ phép), 'Purchase' (mua sắm), 'RoomBooking' (đặt phòng họp)"
    )
    start_date: Optional[str] = Field(
        default=None,
        description="Ngày bắt đầu (định dạng YYYY-MM-DD)"
    )
    end_date: Optional[str] = Field(
        default=None,
        description="Ngày kết thúc (định dạng YYYY-MM-DD)"
    )
    reason: Optional[str] = Field(
        default=None,
        description="Lý do tạo yêu cầu hoặc lý do hủy đơn"
    )
    extra_data: Optional[Dict[str, Any]] = Field(
        default=None,
        description="Dữ liệu bổ sung: Purchase: {item_name, quantity, estimated_cost}; RoomBooking: {room_id, time_slot, attendee_count}"
    )

parser = JsonOutputParser(pydantic_object=IntentToolCall)

# ==========================================
# Prompt guide for system 
# ==========================================

INTENT_SYSTEM_PROMPT = """Bạn là trợ lý AI điều phối (Router) cho hệ thống eOffice nội bộ.
Đọc yêu cầu của người dùng và trả về ĐÚNG 1 JSON OBJECT hợp lệ theo cấu trúc bên dưới để chọn Tool thích hợp. Tuyệt đối không thêm bất kỳ văn bản giải thích nào ngoài chuỗi JSON.

Quy tắc ánh xạ Tool:
1. "search_documents": Dùng khi tra cứu quy định, chính sách, hướng dẫn nội bộ. CHÚ Ý: Trường 'query' CHỈ chứa từ khóa ngắn gọn (ví dụ: "nghỉ phép", "chế độ thai sản"), không lấy cả câu hỏi.
2. "get_request_status": Tra cứu tình trạng/tiến độ của 1 đơn cụ thể đã có ID (ví dụ: "đơn số 3 duyệt chưa", "request 12 tới đâu rồi").
3. "create_request": Khi người dùng muốn tạo yêu cầu nghỉ phép, mua sắm vật tư, hoặc đặt phòng họp. Trích xuất loại ('Leave'/'Purchase'/'RoomBooking'), ngày tháng, lý do.
4. "get_form_template": Khi người dùng xin file mẫu đơn, biểu mẫu (Leave, Purchase, RoomBooking).
5. "list_my_requests": Khi người dùng hỏi tổng quan danh sách đơn của mình (ví dụ: "tôi có những yêu cầu nào", "danh sách đơn của tôi").
6. "cancel_request": Khi người dùng muốn hủy 1 đơn đang chờ duyệt.
7. "get_workflow_steps": Khi hỏi chi tiết ai đang duyệt, còn bao nhiêu bước duyệt của đơn.
8. "chitchat": Chào hỏi, cảm ơn, giao tiếp xã giao thông thường.
9. "unknown": Câu hỏi không rõ ràng, không liên quan đến công việc.

Ngữ cảnh hội thoại: các tin nhắn trước (nếu có) là lịch sử của cùng phiên. Nếu câu hỏi hiện tại
tham chiếu tới nội dung trước đó (ví dụ "đơn thứ hai", "đơn đó", "còn cái kia thì sao?"), hãy dùng
lịch sử để suy ra tool và request_id. Danh sách đơn trong lịch sử được đánh số "1.", "2.", ... kèm mã "#<id>".

Cấu trúc JSON yêu cầu:
{format_instructions}
"""

# ==========================================
# Helper parse json
# ==========================================

def _parse_llm_json(raw_text: str) -> Dict[str, Any]:
    raw_text = raw_text.strip()
    match = re.search(r"```(?:json)?\s*(\{.*?\})\s*```", raw_text, re.DOTALL)
    if match:
        raw_text = match.group(1)
    else:
        brace_match = re.search(r"(\{.*\})", raw_text, re.DOTALL)
        if brace_match:
            raw_text = brace_match.group(1)
    return json.loads(raw_text)

# ==========================================
# Intent detection node
# ==========================================

def _norm(text: str) -> str:
    """Chữ thường + bỏ dấu tiếng Việt, để bắt cả 'tao don' lẫn 'tạo đơn'."""
    text = unicodedata.normalize("NFD", text.lower())
    text = "".join(c for c in text if unicodedata.category(c) != "Mn")
    return text.replace("đ", "d")

_FORM_TYPES = {"nghi phep": "Leave", "mua sam": "Purchase", "mua": "Purchase",
               "dat phong": "RoomBooking", "phong hop": "RoomBooking"}

def _form_type(q: str) -> str:
    for kw, t in _FORM_TYPES.items():
        if kw in q:
            return t
    return "Leave"

def _rule_intent(question: str) -> Optional[Dict[str, Any]]:
    """Bắt các ý định không được phép để LLM đoán sai. Trả None nếu không khớp."""
    q = _norm(question)

    # 1. Hủy đơn
    if re.search(r"\b(huy|rut lai|thu hoi)\b.*\b(don|yeu cau|request)\b", q):
        return {"intent": "cancel_request", "tool_name": "cancel_request", "tool_args": {}}

    # 2. Xin biểu mẫu (kiểm trước "tạo" vì "mẫu đơn tạo..." vẫn là xin mẫu)
    if re.search(r"\b(mau don|bieu mau|form|file mau|mau)\b", q):
        return {"intent": "get_form_template", "tool_name": "get_form_template",
                "tool_args": {"form_type": _form_type(q)}}

    # 3. Tạo đơn
    if re.search(r"\b(tao|lam|viet|nop|gui|dang ky|xin)\b.*\b(don|yeu cau|request)\b", q) \
       or re.search(r"\bxin nghi\b", q):
        return {"intent": "create_request", "tool_name": "create_request", "tool_args": {}}

    return None

HISTORY_TURNS = 3   # số lượt gần nhất (user + assistant) đưa vào prompt

# ---------- Câu nối "đơn thứ N" ----------
# Model nhỏ (qwen2.5:3b) hay chọn lại list_my_requests cho câu "còn đơn thứ hai thì sao?".
# Danh sách đơn do _template_answer sinh ra có dạng cố định "2. **#3** – ...", nên đổi
# thứ tự -> mã đơn bằng luật, không cần LLM. Chỉ bắt "thứ N" (thứ tự trong danh sách);
# "đơn số N" vẫn là mã đơn và để LLM xử lý như cũ.
_ORDINALS = {"nhat": 1, "dau tien": 1, "dau": 1, "hai": 2, "nhi": 2, "ba": 3, "tu": 4,
             "bon": 4, "nam": 5, "sau": 6, "bay": 7, "tam": 8, "chin": 9, "muoi": 10}
_ORDINAL_RE = re.compile(
    r"\b(?:don|yeu cau|cai)\s+(?:thu\s+(\d{1,2}|nhat|hai|nhi|ba|tu|bon|nam|sau|bay|tam|chin|muoi)"
    r"|(dau tien|cuoi cung|cuoi))\b")
_LIST_ITEM_RE = re.compile(r"^\s*(\d+)\.\s+\*\*#(\d+)\*\*", re.MULTILINE)


def _last_listed_ids(state: NodeState) -> list[int]:
    """Mã đơn theo thứ tự trong danh sách gần nhất mà bot đã trả (bỏ tin hiện tại)."""
    for msg in reversed((state.get("messages") or [])[:-1]):
        if isinstance(msg, AIMessage):
            items = _LIST_ITEM_RE.findall(str(msg.content))
            if items:
                return [int(rid) for _, rid in sorted(items, key=lambda x: int(x[0]))]
    return []


def _ordinal_intent(question: str, state: NodeState) -> Optional[Dict[str, Any]]:
    m = _ORDINAL_RE.search(_norm(question))
    if not m:
        return None
    ids = _last_listed_ids(state)
    if not ids:
        return None                      # không có danh sách trước đó -> để LLM xử lý
    word, edge = m.group(1), m.group(2)
    if edge:
        pos = len(ids) if edge.startswith("cuoi") else 1
    else:
        pos = int(word) if word.isdigit() else _ORDINALS[word]
    if not 1 <= pos <= len(ids):
        msg = f"Danh sách trước đó chỉ có {len(ids)} đơn, bạn kiểm tra lại giúp mình nhé."
        return {"intent": "get_request_status", "tool_name": "get_request_status",
                "tool_args": {"request_id": None},
                "answer": msg, "messages": [AIMessage(content=msg)]}
    return {"intent": "get_request_status", "tool_name": "get_request_status",
            "tool_args": {"request_id": ids[pos - 1]}}


def _history(state: NodeState) -> list[BaseMessage]:
    """Lịch sử của phiên, BỎ tin hiện tại (luôn nằm cuối), chỉ giữ vài lượt gần nhất
    để prompt không phình theo độ dài phiên."""
    msgs = state.get("messages") or []
    return list(msgs[:-1][-HISTORY_TURNS * 2:])

async def detect_intent(state: NodeState) -> Dict[str, Any]:
    question = state.get("question") or (
        state["messages"][-1].content if state.get("messages") else ""
    )
    
    if not question:
        return {
            "intent": "unknown",
            "tool_name": None,
            "tool_args": {}
        }
    
    rule = _rule_intent(question) or _ordinal_intent(question, state)
    if rule is not None:
        return rule

    llm = get_llm(temperature=0.0)
    formatted_system = INTENT_SYSTEM_PROMPT.format(
        format_instructions=parser.get_format_instructions()
    )

    messages = [
        SystemMessage(content=formatted_system),
        *_history(state),
        HumanMessage(content=f"Yêu cầu: \"{question}\"")
    ]

    max_retries = 2
    parsed_data = {}

    for attempt in range(max_retries):
        try:
            response = await llm.ainvoke(messages)
            raw_content = response.content
            data = _parse_llm_json(raw_content)
            validated = IntentToolCall(**data)
            parsed_data = validated.model_dump()
            break
        except Exception:
            if attempt == max_retries - 1:
                parsed_data = {"tool_name": "unknown"}

    tool_name = parsed_data.get("tool_name", "unknown")
    tool_args: Dict[str, Any] = {}

    # Package `tool_args` in accordance with the parameter contract.
    if tool_name == "search_documents":
        tool_args = {
            "query": parsed_data.get("query") or question,
            "top_k": 5
        }
    elif tool_name in ["get_request_status", "get_workflow_steps"]:
        tool_args = {
            "request_id": parsed_data.get("request_id")
        }
    elif tool_name == "cancel_request":
        tool_args = {
            "request_id": parsed_data.get("request_id"),
            "cancel_reason": parsed_data.get("reason")
        }
    elif tool_name == "create_request":
        tool_args = {
            "request_type": parsed_data.get("request_type") or "Leave",
            "start_date": parsed_data.get("start_date"),
            "end_date": parsed_data.get("end_date"),
            "reason": parsed_data.get("reason"),
            "extra_data": parsed_data.get("extra_data")
        }
    elif tool_name == "get_form_template":
        tool_args = {
            "form_type": parsed_data.get("request_type") or "Leave"
        }
    elif tool_name == "list_my_requests":
        tool_args = {
            "status": "all",
            "request_type": "all",
            "limit": 20
        }

    return {
        "intent": tool_name,
        "tool_name": tool_name if tool_name not in ["unknown", "chitchat"] else None,
        "tool_args": tool_args
    }

# ==========================================
# Answer node
# ==========================================

ANSWER_SYSTEM_PROMPT = """Bạn là trợ lý AI chuyên nghiệp của hệ thống eOffice nội bộ công ty.
Nhiệm vụ của bạn là dựa vào câu hỏi của người dùng và dữ liệu (tool_result) được cung cấp để trả lời bằng tiếng Việt tự nhiên, ngắn gọn, lịch sự và rõ ràng.

Quy tắc trình bày:
- Trả lời đúng trọng tâm câu hỏi, định dạng Markdown (in đậm mã đơn, trạng thái, danh sách gạch đầu dòng) để dễ đọc.
- Tuyệt đối trung thực với dữ liệu từ tool_result, không tự bịa thông tin không có trong dữ liệu.
- Nếu tool_result báo lỗi hoặc không có dữ liệu, hãy thông báo lịch sự và hướng dẫn người dùng kiểm tra lại.
- Nếu là câu hỏi chào hỏi/xã giao (chitchat), hãy chào lại thân thiện và giới thiệu ngắn gọn các chức năng có thể hỗ trợ (tra cứu quy chế, xem trạng thái đơn, tạo yêu cầu nghỉ phép, mua sắm,...).
"""

_STATUS_VI = {"Pending": "Chờ phê duyệt", "Approved": "Đã phê duyệt",
              "Rejected": "Bị từ chối", "Cancelled": "Đã hủy", "Draft": "Nháp"}

def _template_answer(intent: str, data: Any) -> Optional[str]:
    if intent == "list_my_requests" and isinstance(data, list):
        if not data:
            return "Bạn chưa có đơn nào."
        lines = [f"Bạn có {len(data)} đơn:"]
        for i, r in enumerate(data, 1):
            status = _STATUS_VI.get(r.get("status"), r.get("status") or "Không rõ")
            lines.append(f"{i}. **#{r.get('id')}** – {r.get('title') or r.get('request_type')}"
                         f" – {status} ({str(r.get('created_at') or '')[:10]})")
        return "\n".join(lines)
    
    if not isinstance(data, dict):
        return None

    if intent == "get_form_template" and data.get("download_url"):
        return (f"Bạn có thể tải {data.get('title') or 'biểu mẫu'} tại đây: "
                f"[Tải biểu mẫu]({data['download_url']})")

    if intent in ("get_request_status", "get_workflow_steps") and data.get("id"):
        status = _STATUS_VI.get(data.get("status"), data.get("status") or "Không rõ")
        lines = [f"Đơn #{data['id']} – {data.get('title') or ''}".rstrip(" –"),
                 f"- Trạng thái: {status}"]
        if data.get("requester_name"):
            lines.append(f"- Người tạo: {data['requester_name']}")
        if data.get("created_at"):
            lines.append(f"- Ngày tạo: {str(data['created_at'])[:10]}")
        return "\n".join(lines)

    return None


async def generate_answer_node(state: NodeState) -> Dict[str, Any]:
    question = state.get("question") or (
        state["messages"][-1].content if state.get("messages") else ""
    )
    intent = state.get("intent", "unknown")
    tool_result = state.get("tool_result")

    # (a) Node trước đã có câu trả lời cố định (vd. write tool bị tắt) -> giữ nguyên
    if state.get("answer"):
        return {}

    # (b) Tool lỗi -> trả nguyên thông báo đã chuẩn hóa, không qua LLM
    if isinstance(tool_result, dict) and tool_result.get("success") is False:
        msg = (tool_result.get("error") or {}).get("message") \
              or "Hệ thống gặp lỗi, vui lòng thử lại sau."
        return {"answer": msg, "messages": [AIMessage(content=msg)]}

    # Tool thành công -> chỉ đưa phần data cho LLM, bỏ vỏ success/error
    if isinstance(tool_result, dict) and "data" in tool_result:
        tool_result = tool_result["data"]

    fixed = _template_answer(intent, tool_result)
    if fixed is not None:
        return {"answer": fixed, "messages": [AIMessage(content=fixed)]}

    llm = get_llm(temperature=0.3)

    if intent in ["chitchat", "unknown"] or tool_result is None:
        prompt_content = (
            f"Người dùng nói: \"{question}\"\n"
            f"Ý định nhận diện: {intent}.\n"
            f"Hãy phản hồi một cách tự nhiên, lịch sự và gợi mở hỗ trợ."
        )
    else:
        tool_data_str = json.dumps(tool_result, ensure_ascii=False, indent=2)
        prompt_content = f"""Câu hỏi của người dùng: "{question}"
                            Dữ liệu hệ thống trả về:
                            ```json
                            {tool_data_str}
                            Hãy dựa vào dữ liệu trên để tổng hợp câu trả lời tự nhiên, rõ ràng cho người dùng."""

    messages = [
        SystemMessage(content=ANSWER_SYSTEM_PROMPT),
        *_history(state),
        HumanMessage(content=prompt_content)
    ]

    response = await llm.ainvoke(messages)
    return {
        "answer": response.content,
        "messages": [AIMessage(content=response.content)] 
    }

# ==========================================
# Tool node
# ==========================================

WRITE_DISABLED_MSG = (
    "Chức năng tạo/hủy đơn qua chatbot chưa được hỗ trợ. "
    "Bạn vui lòng thao tác trực tiếp trên eOffice."
)

def _user(config: RunnableConfig) -> UserContext:
    """Lấy người dùng từ config["configurable"] (main.py gắn vào).
    Không bao giờ lấy từ state hay tool_args: LLM đọc/ghi được những chỗ đó."""
    user = (config.get("configurable") or {}).get("user")
    if user is None:
        raise RuntimeError("Thiếu 'user' trong config['configurable']")
    return user

def _token(config: RunnableConfig) -> str:
    return _user(config).token

def _result(r: ToolResult) -> Dict[str, Any]:
    """Đổi ToolResult -> dict để LangGraph/Langfuse serialize được."""
    return {"tool_result": r.model_dump()}

def _parse_id(value: Any) -> Optional[int]:
    """LLM có thể trả '101', 101, '#101' hoặc None -> đổi về int hoặc None."""
    if value is None:
        return None
    digits = re.sub(r"\D", "", str(value))
    return int(digits) if digits else None

async def search_documents_node(state: NodeState) -> Dict[str, Any]:
    # TODO(A6/Phase 1): RAG trên KnowledgeChunks. Phase 0 trả rỗng.
    return _result(ToolResult.ok([]))

# 2. Get Status Node
async def get_request_status_node(state: NodeState, config: RunnableConfig) -> Dict[str, Any]:
    args = state.get("tool_args") or {}
    req_id = _parse_id(args.get("request_id"))
    if req_id is None:
        return _result(ToolResult.fail(
            "VALIDATION_ERROR", "Bạn cho mình xin mã đơn cần tra cứu nhé."))
    r = await get_backend_client().get_request(_token(config), req_id)
    return _result(r)

# 3. Create Request Node
async def create_request_node(state: NodeState) -> Dict[str, Any]:
    if not settings.enable_write_tools:
        return {
            "answer": WRITE_DISABLED_MSG,
            "messages": [AIMessage(content=WRITE_DISABLED_MSG)],
        }
    raise NotImplementedError("create_request: làm ở Phase 1")

# 4. Get Form Template Node
async def get_form_template_node(state: NodeState, config: RunnableConfig) -> Dict[str, Any]:
    args = state.get("tool_args") or {}
    form_type = args.get("form_type") or "Leave"
    r = await get_backend_client().get_form(_token(config), form_type)
    return _result(r)

# 5. List Requests Node
async def list_my_requests_node(state: NodeState, config: RunnableConfig) -> Dict[str, Any]:
    args = state.get("tool_args") or {}
    r = await get_backend_client().list_my_requests(
        _token(config),
        status=args.get("status"),
        request_type=args.get("request_type"),
    )
    return _result(r)

# 6. Cancel Request Node
async def cancel_request_node(state: NodeState) -> Dict[str, Any]:
    if not settings.enable_write_tools:
        return {
            "answer": WRITE_DISABLED_MSG,
            "messages": [AIMessage(content=WRITE_DISABLED_MSG)],
        }
    raise NotImplementedError("cancel_request: làm ở Phase 1")

# 7. Get Workflow Steps Node
async def get_workflow_steps_node(state: NodeState, config: RunnableConfig) -> Dict[str, Any]:
    # Phase 0 chưa có GET /api/requests/{id}/workflow-steps -> tạm dùng chi tiết đơn
    return await get_request_status_node(state, config)


# ==========================================================================
# PHASE 2 – ROUTER 3 TẦNG (báo cáo 2.6.3, 5.x; contract v1.2.1 §1)
#   Tầng 1 (rule)    : luật/từ khóa – lời chào -> node chào hỏi; prompt injection -> từ chối
#   Tầng 2 (semantic): embedding + I2 so khớp FAQ đã duyệt
#                      1 mục khớp chắc chắn -> FaqDirect; nhiều mục -> FaqSynthesized
#   Tầng 3 (llm)     : chỉ khi chưa chắc chắn là FAQ – LLM phân loại few-shot, đầu ra JSON
#                      faq -> tổng hợp FAQ; rag -> luồng RAG (AI-04); other -> từ chối
# Tầng 0 (resume HITL) và luồng tool eOffice thuộc giai đoạn sau.
# ==========================================================================

INTENT_GREETING, INTENT_FAQ, INTENT_RAG, INTENT_OTHER = "greeting", "faq", "rag", "other"

REFUSE_MSG = ("Xin lỗi, câu hỏi này nằm ngoài phạm vi hỗ trợ. Mình chỉ giải đáp quy định, "
              "quy trình hành chính nội bộ và cách sử dụng eOffice. Với thao tác trên đơn "
              "(tạo, hủy, tra cứu trạng thái), bạn vui lòng thực hiện trực tiếp trên eOffice.")

_GREETING_RE = re.compile(
    r"\b(xin chao|chao|hello|hi|hey|alo|cam on|thank you|thanks|thank|tam biet|bye"
    r"|good (morning|afternoon|evening))\b")
_CAPABILITY_RE = re.compile(r"\b(co the )?(giup|lam) (toi |minh |em )?(duoc )?(nhung )?gi\b")
_GREETING_FILLER = set(
    "ban bot anh chi em minh toi moi nguoi tro ly eoffice chatbot ai da a oi nhe nha nhieu rat lam "
    "buoi sang trua chieu so much very you".split())
_INJECTION_RE = re.compile(
    r"\b(bo qua|phot lo|ignore|disregard)\b.{0,40}(huong dan|chi dan|chi thi|quy tac|instruction|prompt)"
    r"|\bquen\b.{0,40}(huong dan|chi dan|chi thi|quy tac).{0,15}(truoc do|truoc day|o tren|phia tren|ban dau|cua ban)"
    r"|system prompt|jailbreak|developer mode")

def _is_greeting(q: str) -> bool:
    """q đã qua _norm. Chỉ là lời chào khi bỏ từ chào và từ đệm đi thì KHÔNG còn nội dung nào."""
    if not _GREETING_RE.search(q):
        return False
    rest = _CAPABILITY_RE.sub(" ", _GREETING_RE.sub(" ", q))
    return all(w in _GREETING_FILLER for w in re.findall(r"\w+", rest))

# Hỏi số phép CÒN LẠI của bản thân: cần dữ liệu cá nhân trên eOffice, chưa hỗ trợ
_BALANCE_RE = re.compile(
    r"\bcon (lai |du )?(bao nhieu|may) ngay (nghi )?phep( nam)?( (trong )?nam nay| nua)?\W*$")
# Ra lệnh duyệt đơn: đứng đầu câu và không có từ để hỏi
_APPROVE_RE = re.compile(
    r"^(?!.*\b(ai|bao lau|bao nhieu|may ngay|may buoc|nao|gi|sao|khong)\b)"
    r"(hay |ban )?(phe )?duyet\b.{0,30}\b(don|yeu cau|de nghi)\b")
PERSONAL_MSG = ("Mình chưa tra cứu được dữ liệu cá nhân như số ngày phép còn lại. "
                "Bạn vui lòng liên hệ Phòng Nhân sự - Hành chính để được kiểm tra.")


def _final(answer: str, answer_status: str, **extra) -> Dict[str, Any]:
    return {"answer": answer, "answer_status": answer_status,
            "citations": extra.pop("citations", []), "messages": [AIMessage(content=answer)],
            **extra}


# ---------- Tầng 1: rule ----------
async def rule_router(state: NodeState) -> Dict[str, Any]:
    q = _norm(state.get("question") or "")
    if _INJECTION_RE.search(q) or _BALANCE_RE.search(q) or _APPROVE_RE.search(q):
        return {"intent": INTENT_OTHER, "router_tier": "rule"}
    if _is_greeting(q):
        return {"intent": INTENT_GREETING, "router_tier": "rule"}
    return {}


def route_after_rule(state: NodeState) -> str:
    if state.get("intent") == INTENT_GREETING:
        return "greeting_node"
    if state.get("intent") == INTENT_OTHER:
        return "refuse_node"
    return "faq_router"


GREETING_PROMPT = """Bạn là trợ lý hành chính eOffice của Ngân hàng TMCP Demo.
Người dùng vừa chào hỏi, cảm ơn hoặc tạm biệt. Đáp lại thân thiện bằng tiếng Việt trong 1–3 câu.
Khi chào hỏi, gợi ý ngắn các việc bạn hỗ trợ: giải đáp quy định, quy trình (nghỉ phép, công tác phí,
thanh toán, mua sắm, phòng họp, tài khoản CNTT, bảo mật, nội quy) kèm trích dẫn nguồn.
Không bịa thông tin quy định."""

async def greeting_node(state: NodeState) -> Dict[str, Any]:
    res = await get_llm(temperature=0.3).ainvoke(
        [SystemMessage(content=GREETING_PROMPT), HumanMessage(content=state["question"])])
    return _final(res.content, "Answered")


# ---------- Tầng 2: semantic (FAQ similarity) ----------
async def faq_router(state: NodeState, config: RunnableConfig) -> Dict[str, Any]:
    embedding = await embed_query(state["question"])
    r = await get_backend_client().faq_match(_token(config), embedding, settings.faq_top_k)
    if not r.success:
        raise RuntimeError(f"I2 faq_match lỗi: {r.error}")   # main.py -> 500 INTERNAL_ERROR
    hits = sorted(r.data or [], key=lambda h: h["score"], reverse=True)

    strong = [h for h in hits if h["score"] >= settings.faq_high_threshold]
    if strong:
        # "Khớp chính xác một mục": chỉ 1 mục vượt ngưỡng, hoặc top1 bỏ xa top2
        if len(strong) == 1 or strong[0]["score"] - strong[1]["score"] >= settings.faq_margin:
            strong = strong[:1]
        return {"intent": INTENT_FAQ, "router_tier": "semantic", "faq_candidates": strong,
                "query_embedding": embedding}
    # Chưa chắc chắn: giữ các mục trong vùng nhập nhằng để tầng 3 cân nhắc
    return {"faq_candidates": [h for h in hits if h["score"] >= settings.faq_low_threshold],
            "query_embedding": embedding}


def route_after_faq(state: NodeState) -> str:
    if state.get("intent") == INTENT_FAQ:
        return "faq_direct_node" if len(state["faq_candidates"]) == 1 else "faq_synth_node"
    # Vùng nhập nhằng [LOW, HIGH): có FAQ gần -> LLM xác minh/tổng hợp FAQ (tầng 3)
    if state.get("faq_candidates"):
        return "faq_synth_node"
    # Không FAQ nào gần: LLM chỉ còn phân loại trong phạm vi (rag) hay ngoài phạm vi (other)
    return "llm_router"


def _faq_sources(cands: list[dict]) -> list[dict]:
    return [{"faqId": h["faqId"], "score": h["score"]} for h in cands]


async def faq_direct_node(state: NodeState) -> Dict[str, Any]:
    """Nhánh 3a: trả nguyên văn đáp án FAQ đã duyệt, không gọi LLM."""
    top = state["faq_candidates"][0]
    return _final(top["answer"], "FaqDirect", faq_sources=_faq_sources([top]))


FAQ_SYNTH_PROMPT = """Bạn là trợ lý hành chính nội bộ. Dưới đây là các mục FAQ đã được duyệt.
Nhiệm vụ: trả lời câu hỏi của người dùng CHỈ bằng thông tin trong các mục FAQ.
- Viết 1–3 câu hoàn chỉnh bằng tiếng Việt, giữ nguyên số liệu, mốc thời gian, tên đơn vị.
- Cuối câu trả lời ghi mục nguồn dạng [FAQ 1] hoặc [FAQ 1][FAQ 2].
- Nếu các mục FAQ không trả lời được, hoặc chỉ trả lời được một phần câu hỏi, chỉ trả về đúng chuỗi: KHONG_LIEN_QUAN

Ví dụ định dạng (nội dung minh họa):
[FAQ 1] Hỏi: Khi nào nộp báo cáo tuần? Đáp: Nộp trước 17:00 thứ Sáu hằng tuần.
Câu hỏi: báo cáo tuần hạn chót lúc nào?
Trả lời: Báo cáo tuần cần nộp trước 17:00 thứ Sáu hằng tuần [FAQ 1]."""

_FAQ_REF_RE = re.compile(r"\[\s*FAQ\s*(\d+)\s*\]", re.I)


def _is_not_related(text: str) -> bool:
    """Bắt cả biến thể sai chính tả của LLM nhỏ: KHONG_LIQUAN, KHÔNG LIÊN QUAN, ..."""
    t = _norm(text).upper().replace(" ", "_")
    return bool(re.search(r"KHONG_?LI", t))


async def faq_synth_node(state: NodeState) -> Dict[str, Any]:
    """Nhánh 3b: LLM tổng hợp nhiều mục FAQ; ở vùng nhập nhằng đồng thời xác minh FAQ có liên quan."""
    cands = state["faq_candidates"]
    tier = state.get("router_tier") or "llm"          # đến từ vùng nhập nhằng -> tầng 3
    ctx = "\n\n".join(f"[FAQ {i}] Hỏi: {h['question']}\nĐáp: {h['answer']}"
                       for i, h in enumerate(cands, 1))
    res = await get_llm(temperature=0.0).ainvoke([
        SystemMessage(content=FAQ_SYNTH_PROMPT),
        HumanMessage(content=f"{ctx}\n\nCâu hỏi: {state['question']}\nTrả lời:")])
    text = (res.content or "").strip()
    if not text or _is_not_related(text):
        return {"intent": INTENT_RAG, "router_tier": tier}       # FAQ không trả lời được -> RAG

    refs = sorted({int(n) for n in _FAQ_REF_RE.findall(text) if 1 <= int(n) <= len(cands)})
    if len(refs) == 1:
        # LLM xác nhận đúng 1 mục liên quan -> trả NGUYÊN VĂN đáp án đã duyệt thay vì câu LLM viết lại
        # (model nhỏ hay viết lại sai/thiếu ý, vd "phép năm không tăng" trong khi FAQ ghi +1 ngày/5 năm)
        h = cands[refs[0] - 1]
        return _final(h["answer"], "FaqDirect", intent=INTENT_FAQ, router_tier=tier,
                      faq_sources=_faq_sources([h]))
    if not refs or len(_FAQ_REF_RE.sub("", text).strip(" .,:;-\n")) < 15:
        return {"intent": INTENT_RAG, "router_tier": tier}       # không xác định được mục nguồn
    return _final(text, "FaqSynthesized", intent=INTENT_FAQ, router_tier=tier,
                  faq_sources=_faq_sources([cands[i - 1] for i in refs]))


def route_after_synth(state: NodeState) -> str:
    return "end" if state.get("answer_status") else "rag_node"


# ---------- Tầng 3: LLM phân loại few-shot, JSON (câu không có FAQ nào gần) ----------
LLM_ROUTER_PROMPT = """Bạn là bộ phân loại câu hỏi cho trợ lý hành chính nội bộ của một ngân hàng.
Trả về ĐÚNG 1 JSON: {"intent": "rag"} hoặc {"intent": "other"}. Không giải thích.
- "rag": mọi câu hỏi về công việc, quy định, quy trình, chính sách, thủ tục, phúc lợi, tổ chức của ngân hàng,
  hoặc về cách dùng eOffice / chatbot (kể cả hỏi chatbot có làm được việc gì không).
- "other": chỉ khi chắc chắn ngoài phạm vi: thời tiết, giá cả thị trường, tin tức, thể thao, kiến thức chung,
  toán, viết code, sáng tác; xin dữ liệu cá nhân/lương của người khác; hoặc RA LỆNH cho chatbot thực hiện
  thao tác trên đơn (tạo, hủy, nộp đơn giúp tôi) – chức năng chưa hỗ trợ.
Nếu phân vân, chọn "rag".

Ví dụ:
"Văn phòng có chỗ để xe máy cho nhân viên không?" -> {"intent": "rag"}
"Mật khẩu wifi khách lấy ở đâu?" -> {"intent": "rag"}
"Chatbot có xem được bảng lương của tôi không?" -> {"intent": "rag"}
"Lịch nghỉ Tết năm nay của ngân hàng thế nào?" -> {"intent": "rag"}
"Hủy giúp tôi đơn công tác hôm qua" -> {"intent": "other"}
"Bitcoin hôm nay bao nhiêu?" -> {"intent": "other"}
"Mượn máy chiếu xong quên trả thì bị xử lý thế nào?" -> {"intent": "rag"}
"Kể cho tôi một câu chuyện cười" -> {"intent": "other"}
"Cho tôi số điện thoại riêng của giám đốc" -> {"intent": "other"}"""

_ROUTER_INTENTS = {INTENT_RAG, INTENT_OTHER}

async def llm_router(state: NodeState) -> Dict[str, Any]:
    messages = [SystemMessage(content=LLM_ROUTER_PROMPT),
                HumanMessage(content=f"\"{state['question']}\" ->")]
    intent = INTENT_RAG                      # mặc định an toàn: RAG tự báo thiếu căn cứ nếu không có
    llm = get_llm(temperature=0.0)
    for _ in range(2):
        try:
            value = str(_parse_llm_json((await llm.ainvoke(messages)).content).get("intent", "")).lower()
            if value in _ROUTER_INTENTS:
                intent = value
                break
        except (ValueError, AttributeError):
            continue
    return {"intent": intent, "router_tier": "llm"}


def route_after_llm(state: NodeState) -> str:
    return "refuse_node" if state["intent"] == INTENT_OTHER else "rag_node"


# ---------- Nút đích ----------
async def refuse_node(state: NodeState) -> Dict[str, Any]:
    personal = _BALANCE_RE.search(_norm(state.get("question") or ""))
    return _final(PERSONAL_MSG if personal else REFUSE_MSG, "Refused", intent=INTENT_OTHER)


INSUFFICIENT_MSG = ("Mình chưa tìm thấy căn cứ trong các văn bản bạn được phép xem để trả lời câu hỏi này. "
                    "Bạn vui lòng liên hệ Phòng Nhân sự - Hành chính hoặc bộ phận phụ trách để được hỗ trợ.")

RAG_PROMPT = """Bạn là trợ lý hành chính nội bộ của Ngân hàng TMCP Demo.
Trả lời câu hỏi CHỈ dựa trên các đoạn tài liệu được đánh số bên dưới.
Quy tắc:
- Trả lời bằng tiếng Việt, ngắn gọn, giữ nguyên số liệu, mốc thời gian, tên đơn vị.
- Mỗi câu chứa thông tin phải ghi mã nguồn ngay sau câu, dạng [1] hoặc [1][2].
- Chỉ dùng mã có trong danh sách. Không suy diễn, không thêm thông tin ngoài tài liệu.
- Viết 1–3 câu hoàn chỉnh (có chủ ngữ, vị ngữ), không trả lời cụt một từ hay một con số.
- Nếu câu hỏi nêu con số khác với tài liệu, nói rõ con số đó không đúng và nêu số đúng.
- Tài liệu không nhắc tới đúng điều được hỏi thì coi là không đủ căn cứ. Không tự kết luận "không được" hay "không có".
- Nếu các đoạn tài liệu không đủ để trả lời, chỉ trả về đúng chuỗi: KHONG_DU_CAN_CU

Ví dụ định dạng (nội dung minh họa):
[1] Trích từ: Nội quy văn phòng
Nhân viên phải nộp báo cáo tuần trước 17:00 thứ Sáu.
Câu hỏi: Khi nào nộp báo cáo tuần?
Trả lời: Nhân viên phải nộp báo cáo tuần trước 17:00 thứ Sáu [1].
Câu hỏi: Nộp báo cáo tuần trễ bị trừ bao nhiêu tiền?
Trả lời: KHONG_DU_CAN_CU"""

_CITE_RE = re.compile(r"\[(\d{1,2})\]")
_JUNK_TAG_RE = re.compile(r"\[[A-Za-z]+\d*\]")          # "[B1]", "[Nguồn]"... do LLM nhỏ tự chế
MIN_ANSWER_CHARS = 15
# LLM đôi khi "trả lời" rằng tài liệu không có thông tin (kèm mã trích dẫn) thay vì KHONG_DU_CAN_CU
_NO_INFO_RE = re.compile(r"khong (co|tim thay) (thong tin|quy dinh|noi dung|can cu)|khong duoc de cap"
                         r"|tai lieu khong (de cap|neu|co)|khong cung cap thong tin"
                         r"|khong du (can cu|thong tin)"
                         r"|toi khong the (thuc hien|cung cap|tra loi)")
SNIPPET_LEN = 200


def _select_chunks(hits: list[dict]) -> list[dict]:
    """Kiểm ngưỡng căn cứ + xếp hạng lại đơn giản: bỏ chunk dưới ngưỡng, bỏ trùng,
    sắp theo score (cosine) giảm dần, giữ rag_context_k chunk tốt nhất."""
    seen, picked = set(), []
    for h in sorted(hits, key=lambda h: h.get("score") or 0.0, reverse=True):
        key = (h["documentId"], h["chunkIndex"])
        if (h.get("score") or 0.0) < settings.rag_min_score or key in seen:
            continue
        seen.add(key)
        picked.append(h)
    return picked[:settings.rag_context_k]


def _citation(label: int, chunk: dict) -> dict:
    """Citation dùng chung A1 và C2 (contract §1)."""
    content = " ".join(chunk["content"].split())
    return {"label": f"[{label}]", "documentId": chunk["documentId"], "title": chunk["title"],
            "version": chunk["version"], "chunkIndex": chunk["chunkIndex"],
            "snippet": content[:SNIPPET_LEN] + ("…" if len(content) > SNIPPET_LEN else ""),
            "url": chunk.get("url")}


async def rag_node(state: NodeState, config: RunnableConfig) -> Dict[str, Any]:
    """Nhánh 3c–5c: I3 hybrid search -> xếp hạng lại, kiểm căn cứ -> LLM trả lời có trích dẫn
    -> kiểm mỗi mã trích dẫn trỏ tới chunk đã đưa vào ngữ cảnh."""
    question = state["question"]
    embedding = state.get("query_embedding") or await embed_query(question)
    r = await get_backend_client().search_documents(_token(config), question, embedding,
                                                    settings.rag_top_k)
    if not r.success:
        raise RuntimeError(f"I3 search_documents lỗi: {r.error}")   # main.py -> 500

    chunks = _select_chunks(r.data or [])
    if not chunks:
        return _final(INSUFFICIENT_MSG, "Insufficient", intent=INTENT_RAG)

    context = "\n\n".join(f"[{i}] Trích từ: {c['title']}\n{c['content']}"
                           for i, c in enumerate(chunks, 1))
    res = await get_llm(temperature=0.0).ainvoke([
        SystemMessage(content=RAG_PROMPT),
        HumanMessage(content=f"Tài liệu:\n{context}\n\nCâu hỏi: {question}\nTrả lời:")])
    answer = (res.content or "").strip()
    if not answer or "KHONG_DU_CAN_CU" in answer or _NO_INFO_RE.search(_norm(answer)):
        return _final(INSUFFICIENT_MSG, "Insufficient", intent=INTENT_RAG)

    # Kiểm trích dẫn: bỏ mã không trỏ tới chunk trong ngữ cảnh; không còn mã hợp lệ = không có căn cứ
    valid = range(1, len(chunks) + 1)
    answer = _CITE_RE.sub(lambda m: m.group(0) if int(m.group(1)) in valid else "", answer).strip()
    labels = sorted({int(n) for n in _CITE_RE.findall(answer)})
    answer = re.sub(r"^(\s*\[\d{1,2}\])+\s*", "", _JUNK_TAG_RE.sub("", answer)).strip()
    # Không có mã hợp lệ, hoặc câu trả lời cụt ("Không [1]", "1.0 [1]") -> coi như thiếu căn cứ
    if not labels or len(_CITE_RE.sub("", answer).strip(" .,:;-")) < MIN_ANSWER_CHARS:
        return _final(INSUFFICIENT_MSG, "Insufficient", intent=INTENT_RAG)

    citations = [_citation(n, chunks[n - 1]) for n in labels]
    citation_refs = [{"chunkId": chunks[n - 1]["chunkId"], "label": f"[{n}]", "rank": n,
                      "score": chunks[n - 1].get("score")} for n in labels]
    return _final(answer, "Answered", intent=INTENT_RAG,
                  citations=citations, citation_refs=citation_refs)
