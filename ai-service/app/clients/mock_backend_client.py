import glob
import itertools
import json
import math
import re
import unicodedata
from pathlib import Path
from typing import Optional
from app.clients.types import ToolResult, NOT_FOUND_MSG
import jwt

_REQUESTS = [
    {"id": 101, "request_type": "Leave", "title": "Đơn xin nghỉ phép",
     "status": "Approved", "created_at": "2026-10-01T08:00:00Z"},
    {"id": 102, "request_type": "Purchase", "title": "Mua màn hình phụ",
     "status": "Pending", "created_at": "2026-10-06T09:30:00Z"},
]
_ids = itertools.count(1)

_session_owner: dict[int, str] = {}

# FAQ giả lập I2: lấy từ out/faq_batch_*.json do `load_faq --dry-run` (AI-01) sinh ra
_FAQ_DIR = Path(__file__).resolve().parents[2] / "out"
_ROLES_RESTRICTED = {"Manager", "Admin"}


def _claims(token: str) -> dict:
    """Mock chỉ cần biết ai gọi; chữ ký đã được core/security.py kiểm trước đó."""
    return jwt.decode(token, options={"verify_signature": False})


def _sub(token: str) -> str:
    return str(_claims(token)["sub"])


def _tokens(text: str) -> list[str]:
    """Chữ thường, bỏ dấu tiếng Việt, tách từ – giả lập full-text search của SQL Server."""
    text = unicodedata.normalize("NFD", text.lower())
    text = "".join(c for c in text if unicodedata.category(c) != "Mn").replace("đ", "d")
    return re.findall(r"[a-z0-9]+", text)


def _can_view(claims: dict, chunk: dict) -> bool:
    """Lọc quyền như BE (contract §2 accessLevel): Restricted theo role, Department theo phòng ban."""
    level = chunk["accessLevel"]
    if level == "Restricted":
        return claims.get("role") in (chunk["roles"] or _ROLES_RESTRICTED)
    if level == "Department":
        return str(claims.get("dept") or claims.get("dept_id") or "") in map(str, chunk["departments"])
    return True                                   # Public, Internal: mọi người dùng đã đăng nhập


def _cos(a: list[float], b: list[float]) -> float:
    dot = sum(x * y for x, y in zip(a, b))
    na, nb = math.sqrt(sum(x * x for x in a)), math.sqrt(sum(y * y for y in b))
    return dot / (na * nb) if na and nb else 0.0


class MockBackendClient:
    def __init__(self):
        self._faqs: Optional[list[dict]] = None
        self._chunks: Optional[list[dict]] = None
        self.saved: list[dict] = []          # tin nhắn đã "lưu" (để test kiểm tra)

    async def aclose(self) -> None: ...

    # ---------- tool eOffice (giai đoạn sau) ----------
    async def list_my_requests(self, token, status=None, request_type=None):
        rows = [r for r in _REQUESTS
                if (not status or status == "all" or r["status"] == status)
                and (not request_type or request_type == "all" or r["request_type"] == request_type)]
        return ToolResult.ok(rows)

    async def get_request(self, token, request_id: int):
        for r in _REQUESTS:
            if r["id"] == request_id:
                return ToolResult.ok({**r, "requester_name": "Nhân viên Test",
                                      "payload": {"reason": "Việc gia đình"}})
        return ToolResult.fail("NOT_FOUND", NOT_FOUND_MSG)

    async def get_form(self, token, form_type: str):
        return ToolResult.ok({"id": 1, "title": f"Mẫu đơn {form_type}", "category": form_type,
                              "download_url": f"https://eoffice.local/templates/{form_type.lower()}.docx",
                              "fields": []})

    # ---------- I1, I2, I4 ----------
    async def create_session(self, token, title: Optional[str] = None):
        session_id = next(_ids)
        _session_owner[session_id] = _sub(token)
        return ToolResult.ok({"sessionId": session_id, "threadId": f"mock-{session_id}"})

    def _load_faqs(self) -> list[dict]:
        if self._faqs is None:
            self._faqs = []
            for p in sorted(glob.glob(str(_FAQ_DIR / "faq_batch_*.json"))):
                with open(p, encoding="utf-8") as f:
                    self._faqs += json.load(f)["items"]
            for i, faq in enumerate(self._faqs, start=1):
                faq["faqId"] = i
        return self._faqs

    async def faq_match(self, token, embedding, top_k: int = 3):
        # Giống BE thật: chỉ FAQ đã duyệt, lọc quyền theo claim role, so cả câu chuẩn và biến thể
        can_restricted = _claims(token).get("role") in _ROLES_RESTRICTED
        hits = []
        for faq in self._load_faqs():
            if faq.get("accessLevel") == "Restricted" and not can_restricted:
                continue
            score = max([_cos(embedding, faq["embedding"])] +
                        [_cos(embedding, v["embedding"]) for v in faq.get("variants") or []])
            hits.append({"faqId": faq["faqId"], "question": faq["question"],
                         "answer": faq["answer"], "score": round(score, 4)})
        hits.sort(key=lambda h: h["score"], reverse=True)
        return ToolResult.ok(hits[:top_k])

    # ---------- I3: search_documents (giả lập hybrid search + RRF của BE) ----------
    def _load_chunks(self) -> list[dict]:
        """Chunk lấy từ out/doc_*.json do `ingest --local --dry-run` (AI-01) sinh ra.
        Dry-run chỉ có văn bản Active nên điều kiện "đang hiệu lực" đã thỏa."""
        if self._chunks is None:
            self._chunks = []
            for p in sorted(glob.glob(str(_FAQ_DIR / "doc_*.json"))):
                with open(p, encoding="utf-8") as f:
                    doc = json.load(f)
                meta, access = doc["metadata"], doc["access"]
                for c in doc["chunks"]:
                    self._chunks.append({
                        "chunkId": doc["documentId"] * 1000 + c["chunkIndex"],
                        "documentId": doc["documentId"], "title": meta["title"],
                        "version": doc["version"], "chunkIndex": c["chunkIndex"],
                        "content": c["content"], "url": meta.get("sourceUrl"),
                        "embedding": c["embedding"], "accessLevel": meta["accessLevel"],
                        "roles": access["roles"], "departments": access["departments"],
                        "tokens": set(_tokens(meta["title"] + " " + c["content"])),
                    })
        return self._chunks

    async def search_documents(self, token, query, embedding, top_k: int = 8, filters=None):
        claims = _claims(token)
        visible = [c for c in self._load_chunks() if _can_view(claims, c)]
        if not visible:
            return ToolResult.ok([])
        q_tokens = set(_tokens(query))
        vec = sorted(visible, key=lambda c: _cos(embedding, c["embedding"]), reverse=True)
        kw = sorted(visible, key=lambda c: len(q_tokens & c["tokens"]), reverse=True)
        # Reciprocal Rank Fusion (k = 60) hợp nhất 2 danh sách
        rrf: dict[int, float] = {}
        for ranking in (vec, kw):
            for rank, c in enumerate(ranking, start=1):
                rrf[c["chunkId"]] = rrf.get(c["chunkId"], 0.0) + 1.0 / (60 + rank)
        by_id = {c["chunkId"]: c for c in visible}
        top = sorted(rrf, key=rrf.get, reverse=True)[:top_k]
        # score trả về = cosine (để AI kiểm ngưỡng căn cứ); thứ tự theo RRF
        return ToolResult.ok([{k: by_id[i][k] for k in ("chunkId", "documentId", "title", "version",
                                                         "chunkIndex", "content", "url")}
                              | {"score": round(_cos(embedding, by_id[i]["embedding"]), 4)}
                              for i in top])

    async def save_message(self, token, session_id, sender_role, content, **kw):
        if _session_owner.get(session_id) != _sub(token):
            return ToolResult.fail("NOT_FOUND", "Không tìm thấy phiên trò chuyện.")
        message_id = next(_ids)
        self.saved.append({"messageId": message_id, "sessionId": session_id,
                           "senderRole": sender_role, "content": content, **kw})
        return ToolResult.ok({"messageId": message_id})
