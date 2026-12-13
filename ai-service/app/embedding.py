import httpx

from app.config import settings


async def embed_query(text: str) -> list[float]:
    """Tạo embedding bge-m3 cho câu hỏi qua Ollama /api/embed (cùng model với ingestion)."""
    async with httpx.AsyncClient(timeout=60) as client:
        r = await client.post(f"{settings.embedding_base_url}/api/embed",
                              json={"model": settings.embedding_model, "input": [text]})
        r.raise_for_status()
    vec = r.json()["embeddings"][0]
    if len(vec) != settings.embedding_dim:
        raise ValueError(f"Embedding {len(vec)} chiều, cần {settings.embedding_dim}")
    return vec
