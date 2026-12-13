import logging
import time
from contextlib import asynccontextmanager
from typing import NoReturn

from fastapi import Depends, FastAPI, HTTPException, Request
from fastapi.middleware.cors import CORSMiddleware
from fastapi.responses import JSONResponse
from langchain_core.messages import HumanMessage
from langfuse import Langfuse
from langfuse.langchain import CallbackHandler
from fastapi.exceptions import RequestValidationError

from app.clients import ToolResult, close_backend_client, get_backend_client
from app.config import settings
from app.core.security import UserContext, get_current_user
from app.graph.builder import graph
from app.schemas import ChatData, ChatRequest, ChatResponse

log = logging.getLogger(__name__)


@asynccontextmanager
async def lifespan(_app):
    yield
    await close_backend_client()


app = FastAPI(title="AI Service", lifespan=lifespan)

# Angular (localhost:4200) gọi thẳng /chat -> cần CORS. Chỉ cho đúng origin của FE.
app.add_middleware(
    CORSMiddleware,
    allow_origins=[o.strip() for o in settings.frontend_url.split(",") if o.strip()],
    allow_methods=["GET", "POST"],
    allow_headers=["Authorization", "Content-Type"],
)

# ==========================================
# Langfuse: khởi tạo client từ Settings
# ==========================================

langfuse_enabled = bool(settings.langfuse_public_key and settings.langfuse_secret_key)
if langfuse_enabled:
    Langfuse(
        public_key=settings.langfuse_public_key,
        secret_key=settings.langfuse_secret_key,
        host=settings.langfuse_host,
    )


def _tracing(user: UserContext, session_id: int) -> tuple[list, dict, str | None]:
    """Tạo trước trace_id rồi gắn vào CallbackHandler -> biết chắc id của trace lượt này.
    Trả (callbacks, metadata, trace_id). Langfuse tắt -> ([], {}, None)."""
    if not langfuse_enabled:
        return [], {}, None
    trace_id = Langfuse.create_trace_id()
    handler = CallbackHandler(trace_context={"trace_id": trace_id})
    # Langfuse đọc 2 khóa này để gom trace theo phiên / người dùng (Sessions, Users)
    metadata = {"langfuse_session_id": str(session_id),
                "langfuse_user_id": str(user.user_id)}
    return [handler], metadata, trace_id


# ==========================================
# Helper
# ==========================================

SESSION_NOT_FOUND_MSG = "Không tìm thấy phiên trò chuyện."
GENERIC_ERROR_MSG = "Hệ thống gặp lỗi, vui lòng thử lại sau."

_STATUS_BY_CODE = {
    "VALIDATION_ERROR": 400,
    "UNAUTHORIZED": 401,
    "PERMISSION_DENIED": 403,
    "NOT_FOUND": 404,
}


def _raise(code: str, message: str) -> NoReturn:
    raise HTTPException(status_code=_STATUS_BY_CODE.get(code, 500),
                        detail={"code": code, "message": message})


def _raise_from(r: ToolResult, not_found_msg: str = SESSION_NOT_FOUND_MSG) -> NoReturn:
    """Đổi ToolResult lỗi của Backend thành HTTPException theo định dạng chung."""
    code = r.error.code if r.error else "INTERNAL_ERROR"
    if code == "NOT_FOUND":
        _raise(code, not_found_msg)          # phiên của người khác cũng rơi vào đây
    if code == "INTERNAL_ERROR":
        _raise(code, GENERIC_ERROR_MSG)
    _raise(code, r.error.message)


def _new_turn(question: str) -> dict:
    """Input cho 1 lượt: reset các trường của lượt, messages thì nối thêm."""
    return {
        "question": question,
        "intent": None,
        "router_tier": None,
        "answer_status": None,
        "faq_candidates": None,
        "faq_sources": None,
        "citations": None,
        "citation_refs": None,
        "query_embedding": None,
        "tool_name": None,
        "tool_args": None,
        "tool_result": None,
        "answer": None,
        "messages": [HumanMessage(content=question)],
    }


# ==========================================
# API Endpoint
# ==========================================

@app.post("/chat", response_model=ChatResponse)
async def chat_endpoint(payload: ChatRequest,
                        user: UserContext = Depends(get_current_user)):
    started = time.perf_counter()
    question = payload.message.strip()
    # A1: 400 khi rỗng/quá dài, kiểm trước mọi lời gọi LLM
    if not question:
        _raise("VALIDATION_ERROR", "Nội dung câu hỏi không được để trống.")
    if len(question) > settings.max_message_len:
        _raise("VALIDATION_ERROR",
               f"Câu hỏi tối đa {settings.max_message_len} ký tự.")

    backend = get_backend_client()

    # 1. Chưa có phiên -> I1 tạo mới (tiêu đề = 50 ký tự đầu câu hỏi)
    session_id = payload.session_id
    if session_id is None:
        r = await backend.create_session(user.token, title=question[:50])
        if not r.success:
            _raise_from(r)
        session_id = int(r.data["sessionId"])

    # 2. I4 lưu tin người dùng TRƯỚC khi chạy graph.
    #    Backend kiểm phiên có thuộc user trong token không -> phiên lạ trả 404 ở đây,
    #    nên graph không bao giờ chạy trên thread của người khác.
    r = await backend.save_message(user.token, session_id, "user", question)
    if not r.success:
        _raise_from(r)

    # 3. Chạy graph trên thread riêng của (user, phiên)
    callbacks, metadata, trace_id = _tracing(user, session_id)
    run_config = {
        "configurable": {"thread_id": f"{user.user_id}:{session_id}", "user": user},
        "callbacks": callbacks,
        "metadata": metadata,
    }
    try:
        final_state = await graph.ainvoke(_new_turn(question), config=run_config)
    except Exception:
        log.exception("Lỗi chạy graph (user=%s, session=%s)", user.user_id, session_id)
        _raise("INTERNAL_ERROR", GENERIC_ERROR_MSG)

    answer = final_state.get("answer") or "Xin lỗi, hệ thống không thể tạo câu trả lời."
    intent = final_state.get("intent") or "other"
    router_tier = final_state.get("router_tier") or "llm"
    answer_status = final_state.get("answer_status") or "Error"
    citations = final_state.get("citations") or []
    latency_ms = int((time.perf_counter() - started) * 1000)

    # 4. I4 lưu tin trả lời. Lỗi ở đây không làm mất câu trả lời: vẫn trả về, chỉ ghi log.
    #    citations gửi I4 dạng [{chunkId, label, rank, score}] – AI-04 điền.
    message_id = None
    r = await backend.save_message(
        user.token, session_id, "assistant", answer,
        intent=intent, router_tier=router_tier, answer_status=answer_status,
        trace_id=trace_id, latency_ms=latency_ms,
        citations=final_state.get("citation_refs") or None,
        faq_sources=final_state.get("faq_sources") or None)
    if r.success:
        message_id = int(r.data["messageId"])
    else:
        log.error("Không lưu được tin trả lời (session=%s): %s", session_id, r.error)

    return ChatResponse(data=ChatData(
        session_id=session_id,
        message_id=message_id,
        answer=answer,
        intent=intent,
        router_tier=router_tier,
        answer_status=answer_status,
        citations=citations,
        latency_ms=latency_ms,
    ))


@app.get("/health")
def health_check():
    return {"status": "ok", "llm": settings.ollama_model, "embedding": settings.embedding_model}


# ==========================================
# Xử lý lỗi: mọi lỗi đều trả {success:false, data:null, error:{code,message}}
# ==========================================

def _error(status: int, code: str, message: str) -> JSONResponse:
    return JSONResponse(status_code=status,
                        content={"success": False, "data": None,
                                 "error": {"code": code, "message": message}})


@app.exception_handler(HTTPException)
async def http_error_handler(request: Request, exc: HTTPException):
    if isinstance(exc.detail, dict):
        return _error(exc.status_code, exc.detail.get("code", "INTERNAL_ERROR"),
                      exc.detail.get("message", GENERIC_ERROR_MSG))
    if exc.status_code >= 500:
        return _error(exc.status_code, "INTERNAL_ERROR", GENERIC_ERROR_MSG)
    code = {400: "VALIDATION_ERROR", 401: "UNAUTHORIZED", 403: "PERMISSION_DENIED",
            404: "NOT_FOUND"}.get(exc.status_code, "VALIDATION_ERROR")
    return _error(exc.status_code, code, str(exc.detail))


@app.exception_handler(RequestValidationError)
async def validation_error_handler(request: Request, exc: RequestValidationError):
    # 422 mặc định của FastAPI -> 400 + định dạng chung
    first = exc.errors()[0] if exc.errors() else {}
    field = ".".join(str(x) for x in first.get("loc", []) if x != "body")
    msg = f"Dữ liệu không hợp lệ: {field}" if field else "Dữ liệu không hợp lệ."
    return _error(400, "VALIDATION_ERROR", msg)   # contract §1: VALIDATION_ERROR = 400


@app.exception_handler(Exception)
async def unhandled_error_handler(request: Request, exc: Exception):
    # Lỗi không lường trước: ghi đủ stack trace vào log, client chỉ thấy câu chung
    log.exception("Lỗi không xử lý: %s %s", request.method, request.url.path)
    return _error(500, "INTERNAL_ERROR", GENERIC_ERROR_MSG)