import httpx
from . import settings as s

def embed(texts: list[str], batch: int = 16) -> list[list[float]]:
    out = []
    with httpx.Client(timeout=300) as c:
        for i in range(0, len(texts), batch):
            r = c.post(f"{s.EMBED_BASE_URL}/api/embed",
                       json={"model": s.EMBED_MODEL, "input": texts[i:i + batch]})
            r.raise_for_status()
            vecs = r.json()["embeddings"]
            for v in vecs:
                if len(v) != s.EMBED_DIM:
                    raise ValueError(f"Vector {len(v)} chiều, cần {s.EMBED_DIM}")
            out.extend(vecs)
    return out