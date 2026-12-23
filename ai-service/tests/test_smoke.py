from fastapi.testclient import TestClient

from app.main import app
from tests.helpers import header, fake_llm, fake_faq, faq_hit


def test_health():
    r = TestClient(app).get("/health")
    assert r.status_code == 200
    body = r.json()
    assert body["status"] == "ok" and body["llm"] and body["embedding"] == "bge-m3"


def test_chat_mock(monkeypatch):
    # Không cần Ollama/BE: embedding + I2 + LLM đều giả
    fake_faq(monkeypatch, [faq_hit(1, 0.95, "Nhân viên chính thức được 12 ngày phép năm.")])
    fake_llm(monkeypatch, [])

    r = TestClient(app).post("/chat", json={"message": "Một năm được nghỉ mấy ngày phép?"},
                             headers=header())

    assert r.status_code == 200, r.text
    assert r.json()["data"]["answer"] == "Nhân viên chính thức được 12 ngày phép năm."


def test_cors_cho_angular():
    r = TestClient(app).options("/chat", headers={
        "Origin": "http://localhost:4200",
        "Access-Control-Request-Method": "POST",
        "Access-Control-Request-Headers": "authorization,content-type"})
    assert r.status_code == 200
    assert r.headers["access-control-allow-origin"] == "http://localhost:4200"

    r = TestClient(app).options("/chat", headers={
        "Origin": "http://evil.example", "Access-Control-Request-Method": "POST"})
    assert "access-control-allow-origin" not in r.headers
