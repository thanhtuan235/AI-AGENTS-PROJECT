"""AI-05 / AI-08: đánh giá AI Service end-to-end qua POST /chat với eval/testset.csv.

Chạy (ai-service đang chạy ở cổng 8001, Ollama đang chạy):
    uv run python -m eval.run_eval
    uv run python -m eval.run_eval --limit 10            # thử nhanh 10 câu
    uv run python -m eval.run_eval --ids T005,T040       # chỉ vài câu

Mock (USE_MOCK=true) hay BE thật (USE_MOCK=false) đều chạy y nguyên: script chỉ gọi /chat.

Kết quả:
    eval/results/run_<thời gian>.csv  – từng câu (có cột manual_score để chấm tay ~30 câu)
    eval/results/run_<thời gian>.md   – bảng chỉ số theo đúng thứ tự sheet "Đánh giá AI Service"
"""
import argparse
import csv
import glob
import json
import math
import os
import platform
import re
import statistics
import subprocess
import threading
import time
import unicodedata
from datetime import datetime
from pathlib import Path

import httpx
import jwt

from app.config import settings

ROOT = Path(__file__).resolve().parent
TESTSET = ROOT / "testset.csv"
RESULTS = ROOT / "results"
OUT_DIR = ROOT.parent / "out"

# Mỗi vai trò dùng một userId khác nhau (khớp seed eOffice: 1 Admin, 2 Manager, 3 Employee)
ROLE_USER = {"Admin": 1, "Manager": 2, "Employee": 3}
ANSWERED = {"Answered", "FaqDirect", "FaqSynthesized"}     # các trạng thái "đã trả lời"


# ---------------------------------------------------------------- tiện ích
def dev_token(role: str) -> str:
    """JWT dev ký bằng JWT_KEY chung (giống eOffice cấp). Chỉ dùng cho đánh giá."""
    now = int(time.time())
    return jwt.encode({"sub": str(ROLE_USER.get(role, 3)), "role": role, "dept_id": 1,
                       "iss": settings.jwt_issuer, "aud": settings.jwt_audience,
                       "iat": now, "exp": now + 4 * 3600},
                      settings.jwt_key, algorithm="HS256")


def norm(text: str) -> str:
    """Chữ thường, bỏ dấu, gộp khoảng trắng, bỏ dấu chấm/phẩy trong số (300.000 == 300000)."""
    text = unicodedata.normalize("NFD", (text or "").lower())
    text = "".join(c for c in text if unicodedata.category(c) != "Mn").replace("đ", "d")
    text = re.sub(r"(?<=\d)[.,](?=\d{3}\b)", "", text)
    return re.sub(r"\s+", " ", text).strip()


def key_facts_hit(answer: str, key_facts: str) -> bool | None:
    """Câu trả lời chứa đủ mọi key fact (tách bằng ';')? None nếu câu không có key fact."""
    facts = [f for f in (key_facts or "").split(";") if f.strip()]
    if not facts:
        return None
    a = norm(answer)
    return all(norm(f) in a for f in facts)


def pct(values: list[float], p: float) -> float | None:
    """Phân vị kiểu nearest-rank (p trong (0, 100]): giá trị nhỏ nhất mà >= p% số mẫu không vượt quá."""
    if not values:
        return None
    xs = sorted(values)
    return xs[max(0, math.ceil(p / 100 * len(xs)) - 1)]


def mean(values: list[float]) -> float | None:
    return statistics.fmean(values) if values else None


# ---------------------------------------------------------------- đo tài nguyên
class ResourceMonitor:
    """Lấy mẫu RAM (ollama + ai-service) và CPU toàn máy mỗi 0,5 s trong lúc chạy."""

    def __init__(self):
        try:
            import psutil
        except ImportError:
            self.psutil = None
            return
        self.psutil = psutil
        self.ram_peak_mb, self.vram_peak_mb, self.cpu_samples = 0.0, None, []
        self._stop = threading.Event()
        self._thread = threading.Thread(target=self._run, daemon=True)

    def _targets(self):
        for p in self.psutil.process_iter(["name", "cmdline"]):
            try:
                name = (p.info["name"] or "").lower()
                cmd = " ".join(p.info["cmdline"] or []).lower()
                if "ollama" in name or ("uvicorn" in cmd and "app.main" in cmd):
                    yield p
            except (self.psutil.NoSuchProcess, self.psutil.AccessDenied):
                continue

    def _vram_mb(self):
        """VRAM GPU đang dùng (MB) qua nvidia-smi; None nếu không có GPU NVIDIA."""
        try:
            out = subprocess.run(["nvidia-smi", "--query-gpu=memory.used", "--format=csv,noheader,nounits"],
                                 capture_output=True, text=True, timeout=5)
            return float(out.stdout.split()[0]) if out.returncode == 0 and out.stdout.strip() else None
        except (OSError, subprocess.SubprocessError, ValueError, IndexError):
            return None

    def _run(self):
        self.psutil.cpu_percent(None)
        tick = 0
        while not self._stop.wait(0.5):
            tick += 1
            if tick % 4 == 1:                         # nvidia-smi chậm -> 2 s lấy một mẫu
                v = self._vram_mb()
                if v is not None:
                    self.vram_peak_mb = max(self.vram_peak_mb or 0.0, v)
            self.cpu_samples.append(self.psutil.cpu_percent(None))
            rss = 0
            for p in self._targets():
                try:
                    rss += p.memory_info().rss
                except (self.psutil.NoSuchProcess, self.psutil.AccessDenied):
                    pass
            self.ram_peak_mb = max(self.ram_peak_mb, rss / 2**20)

    def __enter__(self):
        if self.psutil:
            self._thread.start()
        return self

    def __exit__(self, *exc):
        if self.psutil:
            self._stop.set()
            self._thread.join(timeout=2)


# ---------------------------------------------------------------- môi trường
def environment(health: dict, n_questions: int) -> dict:
    env = {"CPU / RAM máy": platform.processor() or platform.machine(), "GPU (nếu có)": "Không"}
    try:
        import psutil
        env["CPU / RAM máy"] += (f" · {psutil.cpu_count(logical=False)} nhân/"
                                 f"{psutil.cpu_count()} luồng · RAM {psutil.virtual_memory().total / 2**30:.1f} GB")
    except ImportError:
        pass
    try:
        gpu = subprocess.run(["nvidia-smi", "--query-gpu=name,memory.total", "--format=csv,noheader"],
                             capture_output=True, text=True, timeout=5)
        if gpu.returncode == 0 and gpu.stdout.strip():
            env["GPU (nếu có)"] = gpu.stdout.strip().replace("\n", "; ")
    except (OSError, subprocess.SubprocessError):
        pass

    docs = sorted(glob.glob(str(OUT_DIR / "doc_*.json")))
    chunks = 0
    for p in docs:
        with open(p, encoding="utf-8") as f:
            chunks += len(json.load(f)["chunks"])
    env["LLM"] = f"{health.get('llm', settings.ollama_model)} (Ollama)"
    env["Embedding model"] = f"{health.get('embedding', settings.embedding_model)} (Ollama)"
    env["Vector store"] = ("Mock in-memory (out/*.json): cosine + từ khóa + RRF" if settings.use_mock
                           else "SQL Server 2025 – DocumentChunk (VECTOR(1024))")
    env["Số tài liệu / số chunk"] = (f"{len(docs)} / {chunks}" if docs
                                     else "xem bảng KnowledgeDocument / DocumentChunk")
    env["Số câu trong bộ test"] = str(n_questions)
    env["top-k"] = (f"FAQ top-{settings.faq_top_k} · RAG lấy {settings.rag_top_k}, "
                    f"đưa {settings.rag_context_k} chunk vào ngữ cảnh")
    return env


# ---------------------------------------------------------------- chạy
def ask(client: httpx.Client, base_url: str, question: str, role: str) -> dict:
    started = time.perf_counter()
    try:
        r = client.post(f"{base_url}/chat", json={"message": question},
                        headers={"Authorization": f"Bearer {dev_token(role)}"})
        wall_ms = int((time.perf_counter() - started) * 1000)
        body = r.json()
    except (httpx.HTTPError, ValueError) as e:
        return {"http_status": 0, "answer": "", "answer_status": "Error", "intent": "", "router_tier": "",
                "citations": [], "latency_ms": None, "wall_ms": int((time.perf_counter() - started) * 1000),
                "error": str(e)}
    data = body.get("data") or {}
    return {"http_status": r.status_code, "answer": data.get("answer", ""),
            "intent": data.get("intent", ""), "router_tier": data.get("routerTier", ""),
            "answer_status": data.get("answerStatus") or ("Error" if r.status_code != 200 else ""),
            "citations": data.get("citations") or [], "latency_ms": data.get("latencyMs"),
            "wall_ms": wall_ms, "error": (body.get("error") or {}).get("message", "")}


def judge(row: dict, res: dict) -> dict:
    """So kết quả với nhãn của testset. Nhãn dạng "faq|rag" = chấp nhận một trong các giá trị."""
    exp_intents = set(row["expected_intent"].split("|"))
    exp_tiers = set(row["expected_router_tier"].split("|"))
    exp_status = row["expected_answer_status"]
    got_status = res["answer_status"]
    if exp_status in ANSWERED:
        # Câu kỳ vọng được trả lời: FAQ trả thẳng hay tổng hợp đều tính là đúng
        status_ok = got_status in ANSWERED if "faq" in exp_intents else got_status == exp_status
    else:
        status_ok = got_status == exp_status
    cited_docs = {str(c.get("documentId")) for c in res["citations"]}
    # Chỉ chấm trích dẫn khi câu được kỳ vọng trả lời bằng RAG (thực tế đi RAG hoặc chỉ RAG mới đúng)
    expect_cite = (row["expected_document_id"] and exp_status == "Answered" and "rag" in exp_intents
                   and (exp_intents == {"rag"} or res["intent"] == "rag"))
    return {
        "route_ok": res["intent"] in exp_intents,
        "tier_ok": res["router_tier"] in exp_tiers,
        "status_ok": status_ok,
        "citation_ok": (row["expected_document_id"] in cited_docs) if expect_cite else None,
        "key_facts_ok": key_facts_hit(res["answer"], row["key_facts"]) if exp_status in ANSWERED else None,
        "cited_docs": ",".join(sorted(cited_docs)),
    }


def compute_metrics(records: list[dict]) -> dict:
    """records: mỗi phần tử = dòng testset + kết quả ask() + judge()."""
    n = len(records)
    rate = lambda xs: (sum(xs) / len(xs)) if xs else None
    cite = [r["citation_ok"] for r in records if r["citation_ok"] is not None]
    facts = [r["key_facts_ok"] for r in records if r["key_facts_ok"] is not None]
    lat = [r["latency_ms"] for r in records if r["latency_ms"] is not None]
    lat_by = lambda intent: [r["latency_ms"] for r in records
                             if r["latency_ms"] is not None and r["intent"] == intent]
    # Tỷ lệ trả lời không có căn cứ (mục tiêu 4.2.2: <= 10%), trên các câu hệ thống ĐÃ trả lời có nội dung:
    #  - câu đáng lẽ phải Insufficient/Refused (thiếu dữ liệu, không có quyền, ngoài phạm vi) nhưng lại trả lời, hoặc
    #  - câu RAG có trả lời nhưng không trích dẫn đúng tài liệu
    answered = [r for r in records if r["answer_status"] in ANSWERED]
    ungrounded = [r for r in answered
                  if r["expected_answer_status"] not in ANSWERED or r["citation_ok"] is False]
    flow = lambda pred: [r["latency_ms"] for r in records if r["latency_ms"] is not None and pred(r)]
    flows = {
        "FAQ khớp trực tiếp (FaqDirect)": flow(lambda r: r["answer_status"] == "FaqDirect"),
        "FAQ tổng hợp qua LLM (FaqSynthesized)": flow(lambda r: r["answer_status"] == "FaqSynthesized"),
        "RAG có trả lời (Answered)": flow(lambda r: r["answer_status"] == "Answered" and r["intent"] == "rag"),
        "Thiếu căn cứ (Insufficient)": flow(lambda r: r["answer_status"] == "Insufficient"),
        "Từ chối (Refused)": flow(lambda r: r["answer_status"] == "Refused"),
        "Chào hỏi (greeting)": flow(lambda r: r["intent"] == "greeting"),
    }
    return {
        "n": n,
        "ungrounded_rate": rate([r in ungrounded for r in answered]) if answered else None,
        "ungrounded_n": len(ungrounded), "answered_n": len(answered),
        "flows": {k: (len(v), statistics.median(v) if v else None, pct(v, 95)) for k, v in flows.items()},
        "route_acc": rate([r["route_ok"] for r in records]),
        "tier_acc": rate([r["tier_ok"] for r in records]),
        "status_acc": rate([r["status_ok"] for r in records]),
        "citation_acc": rate(cite), "citation_n": len(cite),
        "key_facts_acc": rate(facts), "key_facts_n": len(facts),
        "p50": statistics.median(lat) if lat else None, "p95": pct(lat, 95),
        "faq_avg": mean(lat_by("faq")), "rag_avg": mean(lat_by("rag")),
        "errors": sum(1 for r in records if r["answer_status"] == "Error"),
    }


def by_category(records: list[dict]) -> dict:
    out = {}
    for r in records:
        c = out.setdefault(r["category"], [0, 0])
        c[0] += r["route_ok"] and r["status_ok"]
        c[1] += 1
    return out


# ---------------------------------------------------------------- báo cáo
def fmt_rate(x):
    return "–" if x is None else f"{x * 100:.1f}%"


def fmt_ms(x):
    return "–" if x is None else f"{x:,.0f}".replace(",", ".")


def report(env: dict, m: dict, cats: dict, mon: ResourceMonitor, wrong: list[dict]) -> str:
    lines = ["# ĐÁNH GIÁ AI SERVICE", "",
             f"Thời điểm: {datetime.now():%Y-%m-%d %H:%M} · Chế độ: "
             f"{'MOCK (USE_MOCK=true)' if settings.use_mock else 'BE thật (USE_MOCK=false)'}", "",
             "## Môi trường đo", "", "| Mục | Giá trị |", "|---|---|"]
    lines += [f"| {k} | {v} |" for k, v in env.items()]
    ram = cpu = "– (cài psutil để đo)"
    ram_note = "RAM tiến trình (không gồm VRAM)"
    if mon.psutil:
        ram = f"{mon.ram_peak_mb:,.0f}".replace(",", ".")
        if mon.vram_peak_mb is not None:
            ram_note += f"; VRAM GPU tối đa {mon.vram_peak_mb:,.0f} MB (model chạy trên GPU)".replace(",", ".")
        cpu = f"{mean(mon.cpu_samples):.1f}" if mon.cpu_samples else "–"
    lines += ["", "## Kết quả", "", "| Chỉ số | Cách tính | Kết quả | Ghi chú |", "|---|---|---|---|",
              f"| Độ chính xác Router | Số câu route đúng / tổng số câu | {fmt_rate(m['route_acc'])} | "
              f"intent đúng; tầng đúng {fmt_rate(m['tier_acc'])}; trạng thái đúng {fmt_rate(m['status_acc'])} |",
              f"| Độ chính xác câu trả lời | Chấm tay ~30 câu: đúng / tổng | (chấm tay) | "
              f"tự động theo key_facts: {fmt_rate(m['key_facts_acc'])} trên {m['key_facts_n']} câu |",
              f"| Tỷ lệ trích dẫn đúng | Số câu RAG có citation trỏ đúng doc / số câu RAG | "
              f"{fmt_rate(m['citation_acc'])} | {m['citation_n']} câu RAG có tài liệu đúng |",
              f"| Thời gian phản hồi p50 (ms) | Trung vị latency_ms toàn bộ câu | {fmt_ms(m['p50'])} | |",
              f"| Thời gian phản hồi p95 (ms) | Phân vị 95 latency_ms | {fmt_ms(m['p95'])} | |",
              f"| Latency trung bình FAQ (ms) | Trung bình các câu route=faq | {fmt_ms(m['faq_avg'])} | |",
              f"| Latency trung bình RAG (ms) | Trung bình các câu route=rag | {fmt_ms(m['rag_avg'])} | |",
              f"| Tỷ lệ trả lời không có căn cứ | Câu đã trả lời nhưng lẽ ra phải Insufficient/Refused, "
              f"hoặc RAG trích sai tài liệu / số câu đã trả lời | {fmt_rate(m['ungrounded_rate'])} | "
              f"{m['ungrounded_n']}/{m['answered_n']} câu; mục tiêu ≤ 10% |",
              f"| RAM tối đa (MB) | psutil khi chạy Ollama + AI service | {ram} | {ram_note} |",
              f"| CPU trung bình (%) | psutil | {cpu} | toàn máy |",
              "", f"Lỗi (HTTP ≠ 200 hoặc Error): {m['errors']}/{m['n']}", "",
              "## Thời gian phản hồi theo luồng (so với mục tiêu Mục 4.2.2)", "",
              "| Luồng | Số câu | p50 (ms) | p95 (ms) | Mục tiêu |", "|---|---|---|---|---|"]
    targets = {"FAQ khớp trực tiếp (FaqDirect)": "≤ 2.000 ms",
               "FAQ tổng hợp qua LLM (FaqSynthesized)": "p95 ≤ 8.000 ms",
               "RAG có trả lời (Answered)": "p95 ≤ 15.000 ms"}
    lines += [f"| {k} | {cnt} | {fmt_ms(p50)} | {fmt_ms(p95)} | {targets.get(k, '–')} |"
              for k, (cnt, p50, p95) in m["flows"].items()]
    lines += ["",
              "## Theo nhóm câu (route + trạng thái đúng)", "", "| Nhóm | Đúng / tổng |", "|---|---|"]
    lines += [f"| {c} | {ok}/{tot} |" for c, (ok, tot) in sorted(cats.items())]
    if wrong:
        lines += ["", "## Câu sai (để phân tích)", "",
                  "| ID | Câu hỏi | Kỳ vọng | Thực tế |", "|---|---|---|---|"]
        lines += [f"| {r['id']} | {r['question'][:60]} | {r['expected_intent']}/{r['expected_answer_status']}"
                  f" | {r['intent']}/{r['router_tier']}/{r['answer_status']} |" for r in wrong]
    return "\n".join(lines) + "\n"


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--base-url", default=os.getenv("AI_SERVICE_URL", "http://localhost:8001"))
    ap.add_argument("--limit", type=int, help="chỉ chạy N câu đầu")
    ap.add_argument("--ids", help="danh sách ID, vd T005,T040")
    ap.add_argument("--timeout", type=float, default=180.0)
    a = ap.parse_args()

    with open(TESTSET, encoding="utf-8-sig", newline="") as f:
        rows = list(csv.DictReader(f))
    if a.ids:
        wanted = {x.strip() for x in a.ids.split(",")}
        rows = [r for r in rows if r["id"] in wanted]
    if a.limit:
        rows = rows[:a.limit]

    client = httpx.Client(timeout=a.timeout)
    health = client.get(f"{a.base_url}/health").json()
    print(f"AI Service: {a.base_url} · {health} · {len(rows)} câu · "
          f"{'MOCK' if settings.use_mock else 'BE thật'} (theo .env của máy chạy script)")

    # Khởi động nóng: lần gọi đầu Ollama nạp model vào RAM -> không tính vào kết quả
    print("Khởi động nóng…")
    ask(client, a.base_url, "Mỗi năm được nghỉ phép bao nhiêu ngày?", "Employee")

    records = []
    with ResourceMonitor() as mon:
        for i, row in enumerate(rows, 1):
            res = ask(client, a.base_url, row["question"], row["user_role"])
            rec = {**row, **res, **judge(row, res)}
            records.append(rec)
            mark = "OK " if rec["route_ok"] and rec["status_ok"] else "SAI"
            print(f"[{i:>2}/{len(rows)}] {mark} {row['id']} {res['intent']:8} {res['router_tier']:8} "
                  f"{res['answer_status']:14} {res['latency_ms'] or '-':>6} ms  {row['question'][:45]}")

    m = compute_metrics(records)
    env = environment(health, len(rows))
    wrong = [r for r in records if not (r["route_ok"] and r["status_ok"])]
    md = report(env, m, by_category(records), mon, wrong)

    RESULTS.mkdir(exist_ok=True)
    stamp = datetime.now().strftime("%Y%m%d_%H%M")
    cols = ["id", "category", "user_role", "question", "expected_intent", "intent",
            "expected_router_tier", "router_tier", "expected_answer_status", "answer_status",
            "route_ok", "tier_ok", "status_ok", "expected_document_id", "cited_docs", "citation_ok",
            "key_facts", "key_facts_ok", "latency_ms", "wall_ms", "http_status", "error",
            "answer", "manual_score"]
    with open(RESULTS / f"run_{stamp}.csv", "w", encoding="utf-8-sig", newline="") as f:
        w = csv.DictWriter(f, fieldnames=cols, extrasaction="ignore")
        w.writeheader()
        w.writerows({**r, "manual_score": ""} for r in records)
    (RESULTS / f"run_{stamp}.md").write_text(md, encoding="utf-8")

    print("\n" + md)
    print(f"Đã lưu: eval/results/run_{stamp}.csv và .md")


if __name__ == "__main__":
    main()
