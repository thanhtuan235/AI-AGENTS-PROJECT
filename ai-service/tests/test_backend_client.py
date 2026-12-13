import httpx, pytest, respx
from app.clients.backend_client import BackendClient
from app.clients.types import NOT_FOUND_MSG

BASE, TOKEN = "http://backend.test", "tok-123"

@pytest.fixture
async def client():
    c = BackendClient(BASE)
    yield c
    await c.aclose()

@respx.mock
async def test_list_forward_token_va_boc_envelope(client):
    route = respx.get(f"{BASE}/api/requests").mock(return_value=httpx.Response(
        200, json={"success": True, "data": [{"id": 1}], "error": None}))
    r = await client.list_my_requests(TOKEN, status="Pending", request_type="all")
    assert r.success and r.data == [{"id": 1}]
    req = route.calls.last.request
    assert req.headers["Authorization"] == f"Bearer {TOKEN}"
    assert dict(req.url.params) == {"status": "Pending"}

@pytest.mark.parametrize("status", [403, 404])
@respx.mock
async def test_403_va_404_cung_thong_bao(client, status):
    respx.get(f"{BASE}/api/requests/9").mock(return_value=httpx.Response(status))
    r = await client.get_request(TOKEN, 9)
    assert r.error.code == "NOT_FOUND" and r.error.message == NOT_FOUND_MSG

@respx.mock
async def test_permission_denied_trong_envelope(client):
    respx.get(f"{BASE}/api/requests/9").mock(return_value=httpx.Response(200, json={
        "success": False, "data": None,
        "error": {"code": "PERMISSION_DENIED", "message": "x"}}))
    assert (await client.get_request(TOKEN, 9)).error.code == "NOT_FOUND"

@respx.mock
async def test_401(client):
    respx.get(f"{BASE}/api/forms/Leave").mock(return_value=httpx.Response(401))
    assert (await client.get_form(TOKEN, "Leave")).error.code == "UNAUTHORIZED"

@respx.mock
async def test_timeout(client):
    respx.get(f"{BASE}/api/forms/Leave").mock(side_effect=httpx.ReadTimeout("t"))
    assert (await client.get_form(TOKEN, "Leave")).error.code == "INTERNAL_ERROR"

@respx.mock
async def test_500_khong_lo_chi_tiet(client):
    respx.post(f"{BASE}/internal/messages").mock(
        return_value=httpx.Response(500, text="SqlException at line 42"))
    r = await client.save_message(TOKEN, 1, "user", "hi")
    assert r.error.code == "INTERNAL_ERROR" and "Sql" not in r.error.message

@respx.mock
async def test_i1_i4_dung_internal_service_key_va_camelcase():
    c = BackendClient(BASE, service_key="svc-key")
    s = respx.post(f"{BASE}/internal/sessions").mock(return_value=httpx.Response(
        201, json={"success": True, "data": {"sessionId": 7, "threadId": "t7"}, "error": None}))
    m = respx.post(f"{BASE}/internal/messages").mock(return_value=httpx.Response(
        201, json={"success": True, "data": {"messageId": 99}, "error": None}))

    assert (await c.create_session(TOKEN, "tiêu đề")).data == {"sessionId": 7, "threadId": "t7"}
    r = await c.save_message(TOKEN, 7, "assistant", "ok", intent="faq", router_tier="semantic",
                             answer_status="FaqDirect", latency_ms=120,
                             faq_sources=[{"faqId": 1, "score": 0.9}])
    assert r.data == {"messageId": 99}

    req = m.calls.last.request
    assert req.headers["X-Service-Key"] == "svc-key"
    assert req.headers["Authorization"] == f"Bearer {TOKEN}"
    import json
    body = json.loads(req.content)
    assert body == {"sessionId": 7, "senderRole": "assistant", "content": "ok", "intent": "faq",
                    "routerTier": "semantic", "answerStatus": "FaqDirect", "latencyMs": 120,
                    "faqSources": [{"faqId": 1, "score": 0.9}]}
    assert s.calls.last.request.headers["X-Service-Key"] == "svc-key"
    await c.aclose()

@respx.mock
async def test_i2_faq_match(client):
    route = respx.post(f"{BASE}/internal/faq/match").mock(return_value=httpx.Response(
        200, json={"success": True, "data": [{"faqId": 1, "question": "q", "answer": "a",
                                               "score": 0.91}], "error": None}))
    r = await client.faq_match(TOKEN, [0.1, 0.2], 3)
    assert r.data[0]["faqId"] == 1
    import json
    assert json.loads(route.calls.last.request.content) == {"embedding": [0.1, 0.2], "topK": 3}

@respx.mock
async def test_i4_404_phien_khong_thuoc_nguoi_dung(client):
    respx.post(f"{BASE}/internal/messages").mock(return_value=httpx.Response(404))
    assert (await client.save_message(TOKEN, 5, "user", "hi")).error.code == "NOT_FOUND"
