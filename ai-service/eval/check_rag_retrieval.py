"""Kiểm tra truy hồi RAG (mock I3) và hiệu chỉnh RAG_MIN_SCORE bằng eval/testset.csv.

Chạy: uv run python -m eval.check_rag_retrieval
Cần: Ollama (bge-m3) và out/doc_*.json (ingest --local --dry-run). Không cần BE, không gọi LLM.
"""
import asyncio
import csv
import time
from pathlib import Path

import jwt

from app.clients.mock_backend_client import MockBackendClient
from app.config import settings
from app.embedding import embed_query

TESTSET = Path(__file__).resolve().parent / "testset.csv"


def _token(role: str) -> str:
    return jwt.encode({"sub": "1", "role": role, "exp": int(time.time()) + 600},
                      "calibrate-only-dummy-key-32-bytes!!", algorithm="HS256")


async def main():
    be = MockBackendClient()
    with open(TESTSET, encoding="utf-8-sig", newline="") as f:
        rows = [r for r in csv.DictReader(f)
                if r["category"] in ("rag", "permission", "insufficient")]

    hit, total, top_ok, top_none = 0, 0, [], []
    for r in rows:
        res = (await be.search_documents(_token(r["user_role"]), r["question"],
                                         await embed_query(r["question"]), settings.rag_top_k)).data
        ctx = sorted(res, key=lambda c: c["score"], reverse=True)[:settings.rag_context_k]
        top = ctx[0]["score"] if ctx else 0.0
        expected = r["expected_document_id"]
        if expected:                                   # có tài liệu đúng -> phải truy hồi được
            total += 1
            ok = any(str(c["documentId"]) == expected for c in ctx)
            hit += ok
            top_ok.append(top)
            mark = "OK " if ok else "MISS"
        else:                                          # không có căn cứ / không được phép xem
            top_none.append(top)
            mark = "--  "
        docs = ",".join(str(c["documentId"]) for c in ctx)
        print(f"{mark} {r['id']} {r['user_role']:8} top={top:.3f} ctx=[{docs}] {r['question'][:50]}")

    print(f"\nRecall@{settings.rag_context_k} (tài liệu đúng nằm trong ngữ cảnh): {hit}/{total}")
    print(f"Top score – câu có tài liệu: min {min(top_ok):.3f} | câu không có căn cứ: max {max(top_none):.3f}")
    print(f"Đang dùng RAG_MIN_SCORE={settings.rag_min_score}. Gợi ý: < min(câu có tài liệu); "
          "câu không có căn cứ vượt ngưỡng thì LLM phải tự trả KHONG_DU_CAN_CU.")


if __name__ == "__main__":
    asyncio.run(main())
