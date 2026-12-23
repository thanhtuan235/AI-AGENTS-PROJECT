import logging
from typing import Any, Optional
import httpx
from app.clients.types import ToolResult, NOT_FOUND_MSG

log = logging.getLogger(__name__)


class BackendClient:
    def __init__(self, base_url: str, timeout: float = 10.0, service_key: str = "",
                 transport: Optional[httpx.AsyncBaseTransport] = None):
        # /internal/* cần X-Service-Key; API hội thoại (I1–I4) kèm thêm JWT người dùng (contract §1)
        self._http = httpx.AsyncClient(base_url=base_url, timeout=timeout, transport=transport,
                                       headers={"X-Service-Key": service_key})

    async def aclose(self) -> None:
        await self._http.aclose()

    # ---------- lõi: gọi HTTP + chuẩn hóa ----------
    async def _call(self, method: str, path: str, token: str, **kw) -> ToolResult:
        headers = {"Authorization": f"Bearer {token}"}          # (a) forward token
        try:
            r = await self._http.request(method, path, headers=headers, **kw)
        except httpx.TimeoutException:                           # (b) timeout
            log.warning("Backend timeout: %s %s", method, path)
            return ToolResult.fail("INTERNAL_ERROR", "Hệ thống đang bận, vui lòng thử lại.")
        except httpx.HTTPError as e:                             # (c) mất kết nối
            log.error("Backend unreachable: %s %s (%s)", method, path, e)
            return ToolResult.fail("INTERNAL_ERROR", "Không kết nối được hệ thống.")

        s = r.status_code
        if s in (403, 404):                                      # (d) không lộ đơn tồn tại
            return ToolResult.fail("NOT_FOUND", NOT_FOUND_MSG)
        if s == 401:
            return ToolResult.fail("UNAUTHORIZED", "Phiên đăng nhập đã hết hạn, vui lòng đăng nhập lại.")
        if s == 400:
            return ToolResult.fail("VALIDATION_ERROR", _error_message(r) or "Dữ liệu không hợp lệ.")
        if s >= 500:                                             # (e) giấu chi tiết, ghi log
            log.error("Backend %s %s -> %s: %s", method, path, s, r.text[:500])
            return ToolResult.fail("INTERNAL_ERROR", "Hệ thống gặp lỗi, vui lòng thử lại sau.")

        body: Any = r.json() if r.content else None
        if isinstance(body, dict) and "success" in body:         # (f) bóc envelope
            if body["success"]:
                return ToolResult.ok(body.get("data"))
            err = body.get("error") or {}
            code = err.get("code", "INTERNAL_ERROR")
            if code in ("PERMISSION_DENIED", "NOT_FOUND"):
                return ToolResult.fail("NOT_FOUND", NOT_FOUND_MSG)
            return ToolResult.fail(code, err.get("message", "Có lỗi xảy ra."))
        return ToolResult.ok(body)

    # ---------- 3 hàm đọc cho tool ----------
    async def list_my_requests(self, token: str, status: Optional[str] = None,
                               request_type: Optional[str] = None) -> ToolResult:
        params = {}
        if status and status != "all":
            params["status"] = status
        if request_type and request_type != "all":
            params["type"] = request_type
        return await self._call("GET", "/api/requests", token, params=params)

    async def get_request(self, token: str, request_id: int) -> ToolResult:
        return await self._call("GET", f"/api/requests/{request_id}", token)

    async def get_form(self, token: str, form_type: str) -> ToolResult:
        return await self._call("GET", f"/api/forms/{form_type}", token)

    # ---------- API nội bộ hội thoại (contract §4.2) ----------
    async def create_session(self, token: str, title: Optional[str] = None) -> ToolResult:
        """I1: 201 {sessionId, threadId}."""
        return await self._call("POST", "/internal/sessions", token, json={"title": title})

    async def faq_match(self, token: str, embedding: list[float], top_k: int = 3) -> ToolResult:
        """I2: 200 [{faqId, question, answer, score}] giảm dần theo score."""
        return await self._call("POST", "/internal/faq/match", token,
                                json={"embedding": embedding, "topK": top_k})

    async def search_documents(self, token: str, query: str, embedding: list[float],
                               top_k: int = 8, filters: Optional[dict] = None) -> ToolResult:
        """I3: 200 [{chunkId, documentId, title, version, chunkIndex, content, score, url}]
        (hybrid vector + full-text, RRF; BE đã lọc quyền theo JWT và hiệu lực)."""
        body = {"query": query, "embedding": embedding, "topK": top_k}
        if filters:
            body["filters"] = filters
        return await self._call("POST", "/internal/tools/search-documents", token, json=body)

    async def save_message(self, token: str, session_id: int, sender_role: str, content: str,
                           *, intent: Optional[str] = None, router_tier: Optional[str] = None,
                           answer_status: Optional[str] = None, trace_id: Optional[str] = None,
                           latency_ms: Optional[int] = None, citations: Optional[list] = None,
                           faq_sources: Optional[list] = None) -> ToolResult:
        """I4: 201 {messageId}; 404 nếu phiên không thuộc người dùng."""
        body = {"sessionId": session_id, "senderRole": sender_role, "content": content,
                "intent": intent, "routerTier": router_tier, "answerStatus": answer_status,
                "traceId": trace_id, "latencyMs": latency_ms,
                "citations": citations, "faqSources": faq_sources}
        return await self._call("POST", "/internal/messages", token,
                                json={k: v for k, v in body.items() if v is not None})


def _error_message(r: httpx.Response) -> Optional[str]:
    try:
        b = r.json()
        return (b.get("error") or {}).get("message") or b.get("message")
    except Exception:
        return None