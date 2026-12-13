"""Hiệu chỉnh FAQ_HIGH_THRESHOLD / FAQ_LOW_THRESHOLD bằng eval/testset.csv (AI-02).

Chạy: uv run python -m eval.calibrate_faq
Cần: Ollama (bge-m3) và out/faq_batch_*.json (load_faq --dry-run). Không cần BE.
"""
import asyncio
import csv
import statistics
import time
from pathlib import Path

import jwt

from app.clients.mock_backend_client import MockBackendClient
from app.config import settings
from app.embedding import embed_query

TESTSET = Path(__file__).resolve().parent / "testset.csv"


def _token(role: str) -> str:
    return jwt.encode({"sub": "1", "role": role, "exp": int(time.time()) + 600}, "calibrate-only-dummy-key-32-bytes!!", algorithm="HS256")


def _pct(xs: list[float], p: float) -> float:
    xs = sorted(xs)
    return xs[int(p * (len(xs) - 1))] if xs else 0.0


async def main():
    be = MockBackendClient()
    faq_code = {f["faqId"]: (f.get("tags") or [None])[0] for f in be._load_faqs()}  # tags[0] = FAQ-xxx
    with open(TESTSET, encoding="utf-8-sig", newline="") as f:
        rows = [r for r in csv.DictReader(f) if r["category"] != "greeting"]

    pos, neg, wrong = [], [], []
    for r in rows:
        hits = (await be.faq_match(_token(r["user_role"]), await embed_query(r["question"]), 2)).data
        top = hits[0] if hits else {"faqId": None, "score": 0.0}
        if r["expected_faq_id"]:
            pos.append(top["score"])
            if faq_code.get(top["faqId"]) != r["expected_faq_id"]:
                wrong.append((r["id"], r["question"], faq_code.get(top["faqId"]), top["score"]))
        else:
            neg.append(top["score"])
            print(f"{r['id']:5} {r['category']:13} {top['score']:.3f}  {r['question'][:60]}")

    print("\n== Top-1 sai FAQ ==")
    for w in wrong:
        print(f"  {w[0]} {w[1][:55]} -> {w[2]} ({w[3]:.3f})")
    print(f"\nCâu FAQ ({len(pos)}): sai top1 {len(wrong)} | min {min(pos):.3f} "
          f"p10 {_pct(pos, .1):.3f} median {statistics.median(pos):.3f}")
    print(f"Câu không phải FAQ ({len(neg)}): max {max(neg):.3f} p90 {_pct(neg, .9):.3f} "
          f"median {statistics.median(neg):.3f}")
    print(f"\nĐang dùng: HIGH={settings.faq_high_threshold} LOW={settings.faq_low_threshold}")
    print("Gợi ý: HIGH > max(không phải FAQ); LOW ≈ p10(câu FAQ) để câu FAQ khó vẫn vào vùng nhập nhằng.")


if __name__ == "__main__":
    asyncio.run(main())
