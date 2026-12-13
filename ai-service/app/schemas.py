from typing import Any, Optional
from pydantic import BaseModel, ConfigDict, Field
from pydantic.alias_generators import to_camel


class _Camel(BaseModel):
    """JSON camelCase theo contract §1; trong code Python vẫn dùng snake_case."""
    model_config = ConfigDict(alias_generator=to_camel, populate_by_name=True)


class ChatRequest(_Camel):
    # A1: {sessionId?: int, message: string}. Độ dài kiểm ở main.py để trả 400 (không phải 422)
    session_id: Optional[int] = None
    message: str


class ChatData(_Camel):
    """A1 200: {sessionId, messageId, answer, intent, routerTier, answerStatus, citations, latencyMs}."""
    session_id: int
    message_id: Optional[int] = None
    answer: str
    intent: str
    router_tier: str
    answer_status: str
    citations: list[Any] = Field(default_factory=list)
    latency_ms: int


class ChatResponse(_Camel):
    success: bool = True
    data: ChatData
    error: Optional[Any] = None
