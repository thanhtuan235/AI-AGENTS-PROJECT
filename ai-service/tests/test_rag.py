"""AI-04: RAG – I3 hybrid search, kiểm căn cứ, trả lời có trích dẫn (contract A1, I3, I4)."""
import pytest
from fastapi.testclient import TestClient

from app.clients import get_backend_client
from app.main import app
from tests.helpers import header, fake_llm, fake_faq, faq_hit, chunk_hit, fake_docs

Q = "Nghỉ không hưởng lương tối đa bao nhiêu ngày?"


def chat(message, h=None):
    return TestClient(app).post("/chat", json={"message": message}, headers=h or header())


def rag_setup(monkeypatch, docs, llm_answer):
    """Tầng 2 không khớp FAQ, tầng 3 chọn rag, rồi LLM RAG trả llm_answer."""
    fake_faq(monkeypatch, [faq_hit(1, 0.60)], docs)
    return fake_llm(monkeypatch, ['{"intent": "rag"}', llm_answer])


def test_rag_tra_loi_kem_citation_theo_contract(monkeypatch):
    docs = [chunk_hit(1005, 0.82, "Điều 5. Nghỉ không hưởng lương tối đa 30 ngày trong một năm."),
            chunk_hit(1006, 0.70)]
    llm = rag_setup(monkeypatch, docs, "Bạn được nghỉ không hưởng lương tối đa 30 ngày mỗi năm [1].")

    d = chat(Q).json()["data"]

    assert (d["intent"], d["routerTier"], d["answerStatus"]) == ("rag", "llm", "Answered")
    assert d["citations"] == [{"label": "[1]", "documentId": 1, "title": "Văn bản 1",
                               "version": "1.0", "chunkIndex": 5,
                               "snippet": "Điều 5. Nghỉ không hưởng lương tối đa 30 ngày trong một năm.",
                               "url": None}]
    prompt = llm.calls[-1][-1].content
    assert "[1] Trích từ: Văn bản 1" in prompt and "[2] Trích từ" in prompt


def test_citation_refs_luu_qua_i4(monkeypatch):
    rag_setup(monkeypatch, [chunk_hit(1005, 0.82), chunk_hit(1006, 0.75)],
              "Đây là ý thứ nhất [2]. Đây là ý thứ hai [1][2].")
    chat(Q)
    saved = get_backend_client().saved[-1]
    assert saved["citations"] == [{"chunkId": 1005, "label": "[1]", "rank": 1, "score": 0.82},
                                  {"chunkId": 1006, "label": "[2]", "rank": 2, "score": 0.75}]
    assert saved["answer_status"] == "Answered"


def test_dung_lai_embedding_cua_tang_2(monkeypatch):
    fake_faq(monkeypatch, [faq_hit(1, 0.60)])
    calls = fake_docs(monkeypatch, [])
    fake_llm(monkeypatch, ['{"intent": "rag"}'])
    chat(Q)
    assert calls[0]["query"] == Q and len(calls[0]["embedding"]) == 1024


def test_khong_co_chunk_thi_insufficient_khong_goi_llm_rag(monkeypatch):
    llm = rag_setup(monkeypatch, [], "không được gọi")
    d = chat(Q).json()["data"]
    assert d["answerStatus"] == "Insufficient" and d["citations"] == []
    assert len(llm.calls) == 1                     # chỉ tầng 3 gọi LLM


def test_chunk_duoi_nguong_can_cu_bi_loai(monkeypatch):
    llm = rag_setup(monkeypatch, [chunk_hit(1001, 0.31), chunk_hit(1002, 0.42)], "x")
    assert chat(Q).json()["data"]["answerStatus"] == "Insufficient"
    assert len(llm.calls) == 1


def test_llm_bao_khong_du_can_cu(monkeypatch):
    rag_setup(monkeypatch, [chunk_hit(1001, 0.7)], "KHONG_DU_CAN_CU")
    d = chat("Ngân hàng có chính sách làm việc từ xa không?").json()["data"]
    assert d["answerStatus"] == "Insufficient" and d["citations"] == []


def test_ma_trich_dan_bia_bi_bo(monkeypatch):
    rag_setup(monkeypatch, [chunk_hit(1001, 0.8)], "Nhân viên được nghỉ tối đa 30 ngày [1]. Thêm ý bịa [7].")
    d = chat(Q).json()["data"]
    assert "[7]" not in d["answer"] and [c["label"] for c in d["citations"]] == ["[1]"]


@pytest.mark.parametrize("reply", ["Không [1]", "1.0 [1]"])
def test_tra_loi_cut_coi_la_thieu_can_cu(monkeypatch, reply):
    rag_setup(monkeypatch, [chunk_hit(1001, 0.8)], reply)
    assert chat(Q).json()["data"]["answerStatus"] == "Insufficient"


def test_bo_the_rac_cua_llm(monkeypatch):
    rag_setup(monkeypatch, [chunk_hit(1001, 0.8)], "[B1] Ban Giám đốc và Hội đồng mua sắm phê duyệt [1].")
    d = chat(Q).json()["data"]
    assert d["answer"] == "Ban Giám đốc và Hội đồng mua sắm phê duyệt [1]."


def test_llm_noi_tai_lieu_khong_co_thong_tin_thi_insufficient(monkeypatch):
    rag_setup(monkeypatch, [chunk_hit(1001, 0.8), chunk_hit(1002, 0.7)],
              "Không có thông tin về chính sách làm việc từ xa trong các tài liệu được cung cấp [1][2].")
    d = chat("Ngân hàng có chính sách làm việc từ xa không?").json()["data"]
    assert d["answerStatus"] == "Insufficient" and d["citations"] == []


def test_tra_loi_khong_co_trich_dan_coi_la_thieu_can_cu(monkeypatch):
    rag_setup(monkeypatch, [chunk_hit(1001, 0.8)], "Tối đa 30 ngày.")
    assert chat(Q).json()["data"]["answerStatus"] == "Insufficient"


def test_chunk_trung_lap_va_gioi_han_context(monkeypatch):
    from app.config import settings
    docs = [chunk_hit(1000 + i, 0.9 - i * 0.01) for i in range(8)] + [chunk_hit(1000, 0.95)]
    llm = rag_setup(monkeypatch, docs, "Đây là câu trả lời đủ dài [1].")
    chat(Q)
    prompt = llm.calls[-1][-1].content
    assert f"[{settings.rag_context_k}]" in prompt and f"[{settings.rag_context_k + 1}]" not in prompt


def test_i3_loi_tra_500(monkeypatch):
    from app.clients.types import ToolResult
    fake_faq(monkeypatch, [faq_hit(1, 0.6)])
    fake_llm(monkeypatch, ['{"intent": "rag"}'])

    async def boom(*a, **k):
        return ToolResult.fail("INTERNAL_ERROR", "db down")
    monkeypatch.setattr(get_backend_client(), "search_documents", boom)
    r = chat(Q)
    assert r.status_code == 500 and r.json()["error"]["code"] == "INTERNAL_ERROR"


# ---------- Mock I3: lọc quyền + hybrid giống BE ----------
async def test_mock_i3_loc_quyen_restricted_va_xep_hang():
    from app.clients.mock_backend_client import MockBackendClient
    be = MockBackendClient()
    base = {"version": "1.0", "url": None, "departments": []}
    be._chunks = [
        {**base, "chunkId": 3001, "documentId": 3, "title": "Quy chế mua sắm CNTT", "chunkIndex": 1,
         "content": "hạn mức phê duyệt", "embedding": [1.0, 0.0], "accessLevel": "Restricted",
         "roles": ["Manager", "Admin"], "tokens": {"han", "muc", "phe", "duyet"}},
        {**base, "chunkId": 1005, "documentId": 1, "title": "Quy định nghỉ phép", "chunkIndex": 5,
         "content": "nghỉ không lương", "embedding": [0.6, 0.8], "accessLevel": "Internal",
         "roles": [], "tokens": {"nghi", "khong", "luong"}},
    ]
    tok = lambda role: header(role=role)["Authorization"].removeprefix("Bearer ")
    emp = (await be.search_documents(tok("Employee"), "hạn mức phê duyệt", [1.0, 0.0], 5)).data
    mgr = (await be.search_documents(tok("Manager"), "hạn mức phê duyệt", [1.0, 0.0], 5)).data
    assert [c["chunkId"] for c in emp] == [1005]
    assert mgr[0]["chunkId"] == 3001 and mgr[0]["score"] == 1.0
    assert set(mgr[0]) == {"chunkId", "documentId", "title", "version", "chunkIndex",
                           "content", "score", "url"}
