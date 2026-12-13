import time

import jwt
from langchain_core.messages import AIMessage

import app.graph.nodes as nodes
from app.clients import get_backend_client
from app.config import settings


def header(user_id: int = 3, role: str = "Employee", dept_id: int = 1) -> dict:
    token = jwt.encode(
        {"sub": str(user_id), "role": role, "dept_id": dept_id,
         "iss": settings.jwt_issuer, "aud": settings.jwt_audience,
         "exp": int(time.time()) + 3600},
        settings.jwt_key, algorithm="HS256",
    )
    return {"Authorization": f"Bearer {token}"}


class RecordingLLM:
    """LLM giả: trả lần lượt các câu trong replies và ghi lại prompt nhận được."""
    def __init__(self, replies):
        self.replies, self.calls = iter(replies), []

    async def ainvoke(self, messages):
        self.calls.append(messages)
        return AIMessage(content=next(self.replies))


def fake_llm(monkeypatch, replies) -> RecordingLLM:
    llm = RecordingLLM(replies)
    monkeypatch.setattr(nodes, "get_llm", lambda temperature=0.0: llm)
    return llm


def faq_hit(faq_id: int, score: float, answer: str = None) -> dict:
    return {"faqId": faq_id, "question": f"Câu hỏi FAQ {faq_id}",
            "answer": answer or f"Đáp án FAQ {faq_id}", "score": score}


def fake_faq(monkeypatch, hits: list[dict]) -> None:
    """Thay embedding (Ollama) và I2 bằng dữ liệu cố định -> test không cần Ollama/BE."""
    async def embed(_text):
        return [0.1] * settings.embedding_dim

    async def match(_token, _embedding, top_k=3):
        from app.clients.types import ToolResult
        return ToolResult.ok(hits[:top_k])

    monkeypatch.setattr(nodes, "embed_query", embed)
    monkeypatch.setattr(get_backend_client(), "faq_match", match)
