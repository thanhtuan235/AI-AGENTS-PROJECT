# eOffice Chatbot

Chatbot hành chính tích hợp vào eOffice của ngân hàng: trả lời câu hỏi về quy định, quy trình nội bộ
bằng FAQ đã duyệt và RAG có trích dẫn nguồn, có kiểm soát quyền truy cập theo vai trò.

## Các thành phần

| Thành phần | Công nghệ | Cổng | Thư mục |
|---|---|---|---|
| SQL Server 2025 (EOfficeMockDb, ChatbotDb) | Docker | 1433 | `infra/` |
| Ollama (`qwen2.5:3b`, `bge-m3`) | Cài trên máy | 11434 | — |
| eOffice Mock (đăng nhập, cấp JWT, văn bản) | ASP.NET Core (.NET 10) | 5200 | `backend/EOffice.Mock` |
| Chatbot Backend (phiên, tin nhắn, FAQ, kho tri thức) | ASP.NET Core (.NET 10) | 5100 | `backend/eOfficeChatbot.Api` |
| AI Service (router, FAQ, RAG) | Python, FastAPI, LangGraph | 8001 | `ai-service/` |
| Frontend | Angular 9 | 4200 | `frontend/` |
| Langfuse (tracing, tùy chọn) | Langfuse Cloud | — | — |

Luồng một câu hỏi: Angular → AI Service `POST /chat` → router (luật → so khớp FAQ → LLM)
→ FAQ hoặc RAG qua các API nội bộ của Chatbot Backend → câu trả lời kèm trích dẫn.

---

## 1. Cài đặt cần có

- **Docker Desktop** (Windows dùng WSL 2), cấp cho Docker ít nhất 6 GB RAM.
- **.NET 10 SDK**.
- **Python 3.12–3.13** và **[uv](https://docs.astral.sh/uv/)**.
- **Node.js và npm**: Node.js 14 (theo `.nvmrc`), hoặc Node.js 22 kèm một biến môi trường khi chạy (xem Bước 7).
- **Ollama**, sau đó tải 2 model:
  ```powershell
  ollama pull qwen2.5:3b
  ollama pull bge-m3
  ```
- Ổ đĩa trống ít nhất khoảng 15 GB (image SQL Server kèm Full-Text khoảng 5 GB, hai model khoảng 3,1 GB,
  cộng thêm cache của npm, NuGet và uv).

---

## 2. Cấu hình `.env`

Tất cả service đọc chung một file `.env` ở **thư mục gốc repo**.

```powershell
Copy-Item .env.example .env
```

Mở `.env` và điền (các biến khác giữ nguyên giá trị mặc định):

| Biến | Giá trị |
|---|---|
| `MSSQL_SA_PASSWORD` | Mật khẩu SA, ít nhất 8 ký tự, có chữ hoa, chữ thường, số và ký tự đặc biệt. Không dùng `$ # ; " '` hoặc dấu cách. |
| `ConnectionStrings__EOfficeMockDb`, `ConnectionStrings__ChatbotDb` | Thay `<MSSQL_SA_PASSWORD>` trong cả hai dòng bằng mật khẩu ở trên. |
| `JWT_KEY` | Chuỗi bất kỳ, ít nhất 32 ký tự. Chạy cả hệ thống trên một máy thì tự đặt được, vì mọi service đọc chung `.env`. Nếu các service nằm ở nhiều máy thì phải dùng cùng một khóa. |
| `SERVICE_KEY` | Khóa cho các API nội bộ (`/internal/*` và lấy văn bản từ eOffice Mock). Chuỗi bất kỳ, **không được để trống**. |
| `USE_MOCK` | Đổi thành **`false`** để AI Service gọi Chatbot Backend thật. Mặc định `true` là chạy với dữ liệu giả. |
| `FAQ_HIGH_THRESHOLD`, `FAQ_LOW_THRESHOLD` | Giữ `0.85` và `0.68` (đã hiệu chỉnh). Thiếu hai dòng này thì code dùng `0.85` và `0.70`. |
| `LANGFUSE_PUBLIC_KEY`, `LANGFUSE_SECRET_KEY` | Để trống để tắt tracing. |

Lưu ý:
- `.env` chứa mật khẩu và khóa bí mật, đã nằm trong `.gitignore`. **Không commit, không gửi cả file cho người khác.**
- Sửa `.env` xong phải khởi động lại các service đang chạy.
- Trên Windows, lưu `.env` với kiểu xuống dòng **LF** (xem góc dưới bên phải VS Code), nếu không mật khẩu có thể dính ký tự ẩn.

---

## 3. Chạy hệ thống

Mỗi service (Bước 3, 4, 6, 7) chạy trong một terminal riêng và phải để mở, theo đúng thứ tự dưới đây. Mọi lệnh bắt đầu từ thư mục gốc repo.

### Bước 1. SQL Server

```powershell
docker compose -f infra/docker-compose.yml --env-file .env up -d
docker compose -f infra/docker-compose.yml --env-file .env ps
```

Lần đầu Docker tải image và cài thêm Full-Text Search nên mất vài phút.
Chờ đến khi cột STATUS là `Up ... (healthy)` (khoảng 30–90 giây sau khi container chạy). Hai database do các service .NET
tự tạo bằng migration, không tạo tay. Chi tiết xem `infra/README.md`.

### Bước 2. Ollama

Ollama cài trên máy thường tự chạy nền. Kiểm tra:

```powershell
ollama list        # phải có qwen2.5:3b và bge-m3
```

### Bước 3. eOffice Mock (cổng 5200)

```powershell
cd backend\EOffice.Mock
dotnet run
```

Lần chạy đầu tự tạo `EOfficeMockDb` và nạp dữ liệu mẫu (người dùng, phòng ban, văn bản, biểu mẫu).
Swagger: http://localhost:5200/swagger

### Bước 4. Chatbot Backend (cổng 5100)

```powershell
cd backend\eOfficeChatbot.Api
dotnet run
```

Lần chạy đầu tự tạo `ChatbotDb`. Swagger: http://localhost:5100/swagger

### Bước 5. Nạp kho tri thức (lần đầu, hoặc khi văn bản/FAQ thay đổi)

Cần eOffice Mock, Chatbot Backend và Ollama đang chạy.

```powershell
cd ai-service
uv sync
uv run python -m app.ingestion.ingest       # lập chỉ mục văn bản: đọc từ eOffice, chia đoạn, tạo embedding
uv run python -m app.ingestion.load_faq     # nạp FAQ đã duyệt từ data/faq_seed.csv
```

Một số tùy chọn của `ingest`:
- `--dry-run`: không gọi Backend, chỉ ghi kết quả JSON ra `ai-service/out/` để xem trước.
- `--doc-id <id>`: chỉ lập chỉ mục một văn bản.
- `--local`: đọc `data/documents.csv` thay vì gọi eOffice.

Kết quả đúng: `Xong: 12/12 thành công` và `FAQ: 30 tạo mới, 0 cập nhật` (chạy lại lần sau là `0 tạo mới, 30 cập nhật`).

### Bước 6. AI Service (cổng 8001)

```powershell
cd ai-service
uv run uvicorn app.main:app --port 8001
```

Kiểm tra: http://localhost:8001/health trả `{"status":"ok","llm":"qwen2.5:3b","embedding":"bge-m3"}`.
Swagger: http://localhost:8001/docs

Câu hỏi đầu tiên có thể chậm vì Ollama phải nạp model. Khi sửa code, thêm `--reload` để service tự khởi động lại.

### Bước 7. Frontend (cổng 4200)

```powershell
cd frontend
npm ci
$env:NODE_OPTIONS="--openssl-legacy-provider"    # chỉ cần khi dùng Node.js 17 trở lên; bỏ dòng này với Node.js 14
npm start
```

Chờ terminal hiện `Compiled successfully`, mở http://localhost:4200 và đăng nhập bằng một tài khoản ở mục 4.
URL các service được cấu hình trong `frontend/src/environments/environment.ts`.

---

## 4. Tài khoản mẫu

Mật khẩu chung: `123456`

| Username | Họ tên | Vai trò | Phòng ban |
|---|---|---|---|
| `admin` | Trần Minh Quản | Admin | IT |
| `truongphong.it` | Nguyễn Văn Trưởng | Manager | IT |
| `dev1` | Lê Hoàng An | Employee | IT |
| `truongphong.hr` | Phạm Thị Lan | Manager | HR |
| `hr1` | Đỗ Ngọc Mai | Employee | HR |

Văn bản `Restricted` chỉ Manager và Admin xem được. Dùng một tài khoản Employee và một tài khoản Manager
để thử phân quyền.

Cần token để thử API bằng Swagger hoặc Postman: gọi `POST http://localhost:5200/auth/login`,
lấy `access_token` trong kết quả và gửi kèm header `Authorization: Bearer <token>`.
Frontend không cần `JWT_KEY`.

---

## 5. Test và đánh giá

```powershell
# Unit test AI Service (không cần Backend hay Ollama)
cd ai-service
uv run pytest -q

# Unit test Frontend
cd frontend
npm test

# Bộ đánh giá (cần toàn bộ hệ thống đang chạy, trừ Frontend; USE_MOCK=false)
cd ai-service
uv run python -m eval.run_eval --limit 10                              # thử nhanh 10 câu
uv run python -m eval.run_eval                                         # bộ gốc 80 câu
uv run python -m eval.run_eval --testset testset_v2.csv --split dev    # bộ mở rộng, phần để chỉnh (82 câu)
uv run python -m eval.run_eval --testset testset_v2.csv --split test   # bộ mở rộng, phần báo cáo (189 câu)
```

Kết quả ghi vào `ai-service/eval/results/` (không commit). Kết quả chính thức dùng trong báo cáo
nằm ở `ai-service/eval/official/`. Cách chấm điểm và quy trình dev/test: xem `ai-service/eval/README.md`.

---

## 6. Lỗi thường gặp

| Hiện tượng | Cách xử lý |
|---|---|
| `dotnet run` báo không kết nối được SQL Server, hoặc timeout | SQL Server chưa chạy. Mở Docker Desktop rồi chạy lại Bước 1. |
| Cổng 1433 đã bị chiếm | Tắt SQL Server cài sẵn trên máy, hoặc đặt `MSSQL_PORT=14333` trong `.env` và sửa cổng trong hai connection string. |
| `Login failed for user 'sa'` | Mật khẩu trong connection string khác `MSSQL_SA_PASSWORD`, hoặc đã đổi mật khẩu sau lần chạy SQL Server đầu tiên. Xem mục 6 của `infra/README.md`. |
| `Database 'ChatbotDb' already exists` khi chạy Chatbot Backend | Thường do SQL Server vừa khởi động. Chạy lại `dotnet run`. |
| Service .NET báo `JWT_KEY chưa cấu hình` | Chưa điền `JWT_KEY` trong `.env`, hoặc khóa ngắn hơn 32 ký tự. |
| Ingest báo `Thiếu SERVICE_KEY trong .env` | Điền `SERVICE_KEY` trong `.env` (xem mục 2). |
| Chatbot trả lời nhưng không có dữ liệu thật, hoặc không lưu lịch sử | `USE_MOCK` vẫn là `true`. Đổi thành `false` rồi khởi động lại AI Service. |
| Mọi câu hỏi quy định đều báo chưa tìm thấy căn cứ | Chưa nạp kho tri thức. Chạy lại Bước 5. |
| `Failed to export spans batch code: 401` | Khóa Langfuse sai hoặc hết hạn, không ảnh hưởng câu trả lời. Để trống hai biến `LANGFUSE_*_KEY` để tắt. |
| Gọi API bị 401 dù đã đăng nhập | Các service đang dùng `JWT_KEY` khác nhau, hoặc token đã hết hạn (60 phút). Kiểm tra `.env` rồi đăng nhập lại. |
| `WinError 10061` khi ingest hoặc khi chat | Ollama hoặc một service chưa chạy. Kiểm tra `ollama list` và các cổng 5100, 5200. |
| `npm start` báo `ERR_OSSL_EVP_UNSUPPORTED` | Đang dùng Node.js 17 trở lên. Chạy `$env:NODE_OPTIONS="--openssl-legacy-provider"` trong terminal đó rồi `npm start` lại. |
| Lỗi `Out of diskspace` | Dọn cache: `uv cache clean`, `npm cache clean --force`, `dotnet nuget locals all --clear`, `docker image prune -a`. **Không** chạy `docker volume prune` vì dữ liệu SQL Server nằm trong volume. |
| PowerShell hiển thị tiếng Việt thành `ChÃ o` | Chỉ là lỗi hiển thị của terminal, dữ liệu vẫn đúng UTF-8. |

---

## 7. Tài liệu chi tiết

- `infra/README.md`: SQL Server, Ollama và các lệnh Docker.
- `backend/README.md`: eOffice Mock, Chatbot Backend, danh sách endpoint.
- `ai-service/README.md`: cấu hình và API của AI Service.
- `frontend/README.md`: build và lint Frontend.
- `ai-service/eval/README.md`: bộ câu hỏi đánh giá, cách chạy và chấm điểm.
- `data/README.md`: định dạng `documents.csv` và `faq_seed.csv`.
