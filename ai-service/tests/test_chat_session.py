import pytest
from fastapi.testclient import TestClient

import app.graph.nodes as nodes
from app.graph.builder import graph
from app.main import app
from tests.helpers import header, fake_llm, fake_faq, faq_hit

EOFFICE_LATER = "Luồng tool eOffice (eoffice_task) – giai đoạn sau (contract §6)"


def test_tao_phien_moi_va_tra_du_truong_theo_a1(monkeypatch):
    fake_llm(monkeypatch, ["Chào bạn!"])

    r = TestClient(app).post("/chat", json={"message": "xin chào"}, headers=header())

    assert r.status_code == 200, r.text
    body = r.json()
    assert body["success"] is True and body["error"] is None
    d = body["data"]
    assert set(d) == {"sessionId", "messageId", "answer", "intent", "routerTier",
                      "answerStatus", "citations", "latencyMs"}
    assert isinstance(d["sessionId"], int) and isinstance(d["messageId"], int)
    assert isinstance(d["latencyMs"], int) and d["citations"] == []


def test_hai_luot_cung_phien_nho_ngu_canh(monkeypatch):
    fake_llm(monkeypatch, ["Chào bạn", "Không có gì"])
    client, h = TestClient(app), header()

    r1 = client.post("/chat", json={"message": "xin chào"}, headers=h)
    sid = r1.json()["data"]["sessionId"]
    r2 = client.post("/chat", json={"message": "cảm ơn", "sessionId": sid}, headers=h)

    assert r2.json()["data"]["sessionId"] == sid
    assert r2.json()["data"]["answer"] == "Không có gì"     # không lặp lại answer lượt 1

    snap = graph.get_state({"configurable": {"thread_id": f"3:{sid}"}})
    assert len(snap.values["messages"]) == 4        # 2 lượt x (Human + AI)
    token = h["Authorization"].removeprefix("Bearer ")
    assert token not in str(snap.values) and token not in str(snap.metadata)


def test_phien_cua_nguoi_khac_tra_404(monkeypatch):
    fake_llm(monkeypatch, ["Chào bạn"])
    client = TestClient(app)

    sid = client.post("/chat", json={"message": "xin chào"},
                      headers=header(user_id=3)).json()["data"]["sessionId"]
    r = client.post("/chat", json={"message": "đơn của tôi", "sessionId": sid},
                    headers=header(user_id=4))

    assert r.status_code == 404
    assert r.json()["error"]["code"] == "NOT_FOUND"
    # graph không chạy trên thread của user 4
    assert graph.get_state({"configurable": {"thread_id": f"4:{sid}"}}).values == {}


def test_cau_hoi_rong_tra_400():
    r = TestClient(app).post("/chat", json={"message": "   "}, headers=header())
    assert r.status_code == 400
    assert r.json()["error"]["code"] == "VALIDATION_ERROR"


def test_trace_id_khi_bat_langfuse(monkeypatch):
    import app.main as main
    from app.clients import get_backend_client

    fake_llm(monkeypatch, ["Chào bạn"])
    monkeypatch.setattr(main, "langfuse_enabled", True)

    TestClient(app).post("/chat", json={"message": "xin chào"}, headers=header())

    saved = get_backend_client().saved
    assert saved[-1]["senderRole"] == "assistant"
    trace_id = saved[-1]["trace_id"]
    assert isinstance(trace_id, str) and len(trace_id) == 32


def test_thieu_token_tra_401_dinh_dang_chung():
    r = TestClient(app).post("/chat", json={"message": "xin chào"})
    assert r.status_code == 401
    assert r.json() == {"success": False, "data": None,
                        "error": {"code": "UNAUTHORIZED", "message": "Thiếu token."}}


def test_body_sai_tra_400_dinh_dang_chung():
    r = TestClient(app).post("/chat", json={"sessionId": "abc"}, headers=header())
    assert r.status_code == 400
    body = r.json()
    assert body["success"] is False and body["error"]["code"] == "VALIDATION_ERROR"


def test_graph_loi_tra_500_thong_bao_chung(monkeypatch):
    fake_faq(monkeypatch, [faq_hit(1, 0.5)])

    def boom(temperature=0.0):
        raise RuntimeError("Ollama chết: connection refused 127.0.0.1:11434")
    monkeypatch.setattr(nodes, "get_llm", boom)

    r = TestClient(app).post("/chat", json={"message": "quy định công tác phí"}, headers=header())

    assert r.status_code == 500
    assert r.json()["error"] == {"code": "INTERNAL_ERROR",
                                 "message": "Hệ thống gặp lỗi, vui lòng thử lại sau."}
    assert "Ollama" not in r.text and "11434" not in r.text   # không lộ chi tiết


def test_swagger_co_nut_authorize():
    schema = TestClient(app).get("/openapi.json").json()
    assert "HTTPBearer" in schema["components"]["securitySchemes"]


# ---------- Phase 0: tool eOffice – giữ test, bật lại ở giai đoạn sau ----------
@pytest.mark.skip(reason=EOFFICE_LATER)
def test_cau_noi_dung_lich_su():
    ...


@pytest.mark.skip(reason=EOFFICE_LATER)
def test_don_thu_n_doi_bang_luat_khong_goi_llm():
    ...


def test_thu_hai_la_ngay_trong_tuan_khong_bi_bat():
    # Hàm luật vẫn còn trong nodes.py cho giai đoạn sau
    from app.graph.nodes import _ordinal_intent
    from langchain_core.messages import AIMessage, HumanMessage
    state = {"messages": [AIMessage(content="Bạn có 2 đơn:\n1. **#101** – A\n2. **#102** – B"),
                          HumanMessage(content="x")]}
    assert _ordinal_intent("thứ hai tuần sau tôi bận", state) is None
    assert _ordinal_intent("cái thứ hai", state)["tool_args"]["request_id"] == 102
    assert _ordinal_intent("đơn cuối cùng", state)["tool_args"]["request_id"] == 102
