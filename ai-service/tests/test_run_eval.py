"""AI-05: kiểm tra logic chấm điểm của eval/run_eval.py (không cần Ollama/BE)."""
from fastapi.testclient import TestClient

from app.main import app
from eval.run_eval import ask, compute_metrics, judge, key_facts_hit, pct
from tests.helpers import fake_faq, fake_llm, faq_hit, chunk_hit


def row(**kw):
    base = {"id": "T1", "category": "rag", "question": "q", "expected_intent": "rag",
            "expected_router_tier": "llm", "expected_answer_status": "Answered",
            "expected_faq_id": "", "expected_doc_code": "", "expected_document_id": "1",
            "user_role": "Employee", "key_facts": "30 ngày", "note": ""}
    return base | kw


def test_key_facts_bo_dau_va_dau_cham_trong_so():
    assert key_facts_hit("Phụ cấp 300000 VND/ngày", "300.000") is True
    assert key_facts_hit("Nghi khong luong toi da 30 ngay", "30 ngày;Trưởng phòng") is False
    assert key_facts_hit("x", "") is None


def test_pct_nearest_rank():
    xs = list(range(1, 101))
    assert pct(xs, 50) == 50 and pct(xs, 95) == 95 and pct([], 50) is None


def test_judge_faq_chap_nhan_direct_hoac_synth():
    r = row(category="faq", expected_intent="faq", expected_router_tier="semantic",
            expected_answer_status="FaqDirect", expected_document_id="1", key_facts="")
    res = {"intent": "faq", "router_tier": "llm", "answer_status": "FaqSynthesized",
           "citations": [], "answer": "a"}
    j = judge(r, res)
    assert j["route_ok"] and j["status_ok"] and not j["tier_ok"] and j["citation_ok"] is None


def test_judge_citation_chi_tinh_cau_rag_co_tai_lieu():
    res = {"intent": "rag", "router_tier": "llm", "answer_status": "Answered",
           "citations": [{"documentId": 1}], "answer": "Tối đa 30 ngày [1]"}
    assert judge(row(), res)["citation_ok"] is True
    assert judge(row(expected_document_id="5"), res)["citation_ok"] is False
    insuff = row(expected_answer_status="Insufficient", expected_document_id="")
    assert judge(insuff, res | {"answer_status": "Insufficient"})["citation_ok"] is None


def test_compute_metrics():
    recs = [
        {"route_ok": True, "tier_ok": True, "status_ok": True, "citation_ok": True,
         "key_facts_ok": True, "latency_ms": 100, "intent": "faq", "answer_status": "FaqDirect",
         "expected_answer_status": "FaqDirect"},
        {"route_ok": False, "tier_ok": False, "status_ok": False, "citation_ok": False,
         "key_facts_ok": None, "latency_ms": 900, "intent": "rag", "answer_status": "Answered",
         "expected_answer_status": "Answered"},
        {"route_ok": True, "tier_ok": True, "status_ok": True, "citation_ok": None,
         "key_facts_ok": None, "latency_ms": None, "intent": "other", "answer_status": "Error",
         "expected_answer_status": "Refused"},
    ]
    m = compute_metrics(recs)
    assert round(m["route_acc"], 3) == 0.667 and m["citation_acc"] == 0.5 and m["citation_n"] == 2
    assert m["faq_avg"] == 100 and m["rag_avg"] == 900 and m["p50"] == 500 and m["errors"] == 1
    # 2 câu đã trả lời, 1 câu RAG trích sai tài liệu -> 50% không có căn cứ
    assert m["answered_n"] == 2 and m["ungrounded_n"] == 1 and m["ungrounded_rate"] == 0.5
    assert m["flows"]["FAQ khớp trực tiếp (FaqDirect)"] == (1, 100, 100)


def test_ask_goi_chat_that_qua_testclient(monkeypatch):
    fake_faq(monkeypatch, [faq_hit(1, 0.6)],
             [chunk_hit(1005, 0.8, "Điều 5. Nghỉ không hưởng lương tối đa 30 ngày.")])
    fake_llm(monkeypatch, ['{"intent": "rag"}', "Tối đa 30 ngày mỗi năm [1]."])
    res = ask(TestClient(app), "http://testserver", "Nghỉ không lương tối đa?", "Employee")
    assert res["http_status"] == 200 and res["answer_status"] == "Answered"
    j = judge(row(), res)
    assert j["route_ok"] and j["status_ok"] and j["citation_ok"] and j["key_facts_ok"]


def test_nhan_faq_hoac_rag_chap_nhan_ca_hai():
    r = row(expected_intent="faq|rag", expected_router_tier="semantic|llm", expected_faq_id="FAQ-019")
    via_faq = {"intent": "faq", "router_tier": "llm", "answer_status": "FaqDirect",
               "citations": [], "answer": "Mỗi lượt tối đa 30 ngày"}
    via_rag = {"intent": "rag", "router_tier": "llm", "answer_status": "Answered",
               "citations": [{"documentId": 9}], "answer": "Tối đa 30 ngày [1]"}
    j1, j2 = judge(r, via_faq), judge(r, via_rag)
    assert j1["route_ok"] and j1["status_ok"] and j1["citation_ok"] is None   # đi FAQ: không chấm citation
    assert j2["route_ok"] and j2["status_ok"] and j2["citation_ok"] is False  # đi RAG: phải trích đúng doc
