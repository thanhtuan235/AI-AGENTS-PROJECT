# AI Service

FastAPI + LangGraph, gọi LLM qua Ollama (OpenAI-compatible). Nhận câu hỏi từ Angular, kiểm JWT,
chạy graph `detect_intent → tool node → generate_answer`, gọi Chatbot Backend để đọc dữ liệu và lưu tin.

## Cấu trúc

```
ai-service/
├── app/
│   ├── main.py                 # POST /chat, GET /health, xử lý lỗi theo định dạng chung
│   ├── config.py               # Settings (pydantic-settings), đọc .env ở gốc repo
│   ├── llm.py                  # get_llm(): ChatOpenAI trỏ vào Ollama
│   ├── schemas.py              # ChatRequest / ChatResponse
│   ├── core/security.py        # Kiểm JWT HS256 -> UserContext
│   ├── clients/
│   │   ├── backend_client.py   # httpx gọi Chatbot Backend (forward token) -> ToolResult
│   │   ├── mock_backend_client.py  # dữ liệu giả khi USE_MOCK=true
│   │   └── types.py            # ToolResult{success, data, error}
│   └── graph/                  # state, nodes, builder (MemorySaver, thread_id = user:session)
└── tests/                      # pytest + respx, không cần .env / Backend / Ollama
```

## Yêu cầu

- Python 3.12–3.13, [uv](https://docs.astral.sh/uv/)
- Ollama đang chạy, đã `ollama pull qwen2.5:3b` và `ollama pull bge-m3` (xem `infra/README.md`)
- Chạy thật (USE_MOCK=false): eOffice Mock (5200) và Chatbot Backend (5100) đang chạy (xem `backend/README.md`)

## Cấu hình

Dùng chung file `.env` ở **gốc repo** (copy từ `.env.example`). Có thể tạo `ai-service/.env` để ghi đè riêng.
Biến môi trường của shell ưu tiên hơn cả hai file.

| Biến | Mặc định | Ghi chú |
|---|---|---|
| `JWT_KEY` | — | **Bắt buộc**, giống hệt khóa eOffice Mock / Chatbot Backend dùng |
| `JWT_ISSUER` / `JWT_AUDIENCE` | `eoffice-mock` / `eoffice-chatbot` | |
| `CHATBOT_BACKEND_URL` | `http://localhost:5100` | |
| `BACKEND_TIMEOUT` | `10` | giây |
| `USE_MOCK` | `true` | `false` = gọi Chatbot Backend thật |
| `ENABLE_WRITE_TOOLS` | `false` | Phase 0 tắt tạo/hủy đơn |
| `OLLAMA_BASE_URL` / `OLLAMA_MODEL` | `http://localhost:11434/v1` / `qwen2.5:3b` | |
| `LANGFUSE_PUBLIC_KEY` / `LANGFUSE_SECRET_KEY` / `LANGFUSE_HOST` | trống / cloud | Để trống = tắt tracing |

Không bao giờ ghi khóa thật vào README hay file được commit.

## Chạy

```bash
cd ai-service
uv sync
uv run uvicorn app.main:app --reload --port 8001
```

Swagger: http://localhost:8001/docs (nút Authorize: dán `access_token` từ `POST :5200/auth/login`).

## Test

```bash
uv run pytest -q
```

`tests/conftest.py` tự đặt `JWT_KEY` giả và `USE_MOCK=true`, nên test chạy được trên máy sạch.

## API

Lỗi luôn có dạng `{ "success": false, "data": null, "error": { "code": "...", "message": "..." } }`,
`code` ∈ `VALIDATION_ERROR | NOT_FOUND | PERMISSION_DENIED | UNAUTHORIZED | INTERNAL_ERROR`.

### `GET /health`
```json
{ "status": "ok" }
```

### `POST /chat` (cần `Authorization: Bearer <token>`)
```json
{ "message": "Danh sách đơn của tôi", "session_id": null }
```
`session_id` = `null` → tạo phiên mới qua Backend. Trả thẳng object (không bọc envelope):
```json
{
  "message_id": 12, "session_id": 5, "answer": "Bạn có 3 đơn: ...",
  "intent": "list_my_requests", "router_tier": null, "sources": [], "trace_id": "..."
}
```
`router_tier` = `null` và `sources` = `[]` cho đến Phase 1–2.

## Luồng một lượt chat

1. Kiểm JWT → `UserContext(user_id, role, dept_id, token)`.
2. Chưa có phiên → `POST /api/chat/sessions`; lưu tin user qua `POST /api/chat/messages`
   (phiên của người khác → 404, graph không chạy).
3. Chạy graph với `config["configurable"]["user"]` — user/token **không** nằm trong state mà LLM đọc được.
4. Tool đọc gọi `GET /api/requests`, `/api/requests/{id}`, `/api/forms/{type}`; 403/404 đều thành
   "Không tìm thấy yêu cầu phù hợp.". Ý định tạo/hủy đơn → "chức năng chưa hỗ trợ".
5. Lưu câu trả lời (kèm `intent`, `trace_id`) rồi trả về.
