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


def chunk_hit(chunk_id: int, score: float, content: str = None, document_id: int = 1) -> dict:
    return {"chunkId": chunk_id, "documentId": document_id, "title": f"Văn bản {document_id}",
            "version": "1.0", "chunkIndex": chunk_id % 1000,
            "content": content or f"Nội dung chunk {chunk_id}", "score": score, "url": None}


def fake_docs(monkeypatch, hits: list[dict]) -> list:
    """Thay I3 bằng dữ liệu cố định; trả list các lời gọi để test kiểm tham số."""
    calls = []

    async def search(token, query, embedding, top_k=8, filters=None):
        from app.clients.types import ToolResult
        calls.append({"query": query, "embedding": embedding, "top_k": top_k})
        return ToolResult.ok(hits[:top_k])

    monkeypatch.setattr(get_backend_client(), "search_documents", search)
    return calls


def fake_faq(monkeypatch, hits: list[dict], docs: list[dict] = None) -> None:
    """Thay embedding (Ollama), I2 và I3 bằng dữ liệu cố định -> test không cần Ollama/BE.
    docs mặc định rỗng: luồng RAG trả Insufficient mà không gọi LLM."""
    fake_docs(monkeypatch, docs or [])
    async def embed(_text):
        return [0.1] * settings.embedding_dim

    async def match(_token, _embedding, top_k=3):
        from app.clients.types import ToolResult
        return ToolResult.ok(hits[:top_k])

    monkeypatch.setattr(nodes, "embed_query", embed)
    monkeypatch.setattr(get_backend_client(), "faq_match", match)
