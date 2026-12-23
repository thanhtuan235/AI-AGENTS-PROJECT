from typing import Annotated, Any, Dict, List, Optional
from typing_extensions import TypedDict
from langchain_core.messages import BaseMessage
from langgraph.graph.message import add_messages

class NodeState(TypedDict, total=False):
    question: str

    # Kết quả router (contract §1: intent, routerTier, answerStatus)
    intent: Optional[str]            # greeting | faq | rag | other
    router_tier: Optional[str]       # rule | semantic | llm
    answer_status: Optional[str]     # Answered | FaqDirect | FaqSynthesized | Insufficient | Refused | Error

    # Tầng 2: các mục FAQ khớp (đã lọc theo ngưỡng) -> faq_sources khi lưu I4
    faq_candidates: Optional[List[Dict[str, Any]]]
    faq_sources: Optional[List[Dict[str, Any]]]
    citations: Optional[List[Dict[str, Any]]]       # A1: Citation[] cho FE – AI-04 điền
    citation_refs: Optional[List[Dict[str, Any]]]   # I4: [{chunkId, label, rank, score}] – AI-04 điền
    query_embedding: Optional[List[float]]          # tầng 2 tính, RAG dùng lại (không embed 2 lần)

    # Luồng tool eOffice (giai đoạn sau, chưa nối vào graph ở Phase 2)
    tool_name: Optional[str]
    tool_args: Optional[Dict[str, Any]]
    tool_result: Optional[Any]

    answer: Optional[str]

    # add_messages: append message instead of overwrite
    messages: Annotated[List[BaseMessage], add_messages]
