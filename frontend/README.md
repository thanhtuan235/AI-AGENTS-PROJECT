# eOffice Chatbot UI

Ứng dụng frontend Angular cho eOffice Chatbot.

## Yêu cầu

- Node.js 14.x (phiên bản dự án được khai báo trong file `.nvmrc` ở thư mục gốc).
- npm đi kèm Node.js.
- Các dịch vụ cần chạy trước frontend để sử dụng đầy đủ chức năng:
  - eOffice Mock: `http://localhost:5200`
  - Chatbot Backend: `http://localhost:5100`
  - AI Service: `http://localhost:8001`

## Khởi động backend trước

Trước khi chạy frontend, khởi động SQL Server/Ollama theo hướng dẫn tại [infra/README.md](../infra/README.md), sau đó chạy từng service trong terminal riêng từ thư mục gốc repository:

1. eOffice Mock:

   ```powershell
   cd backend\EOffice.Mock
   dotnet run
   ```

2. Chatbot Backend:

   ```powershell
   cd backend\eOfficeChatbot.Api
   dotnet run
   ```

3. AI Service:

   ```powershell
   cd ai-service
   uv sync
   uv run uvicorn app.main:app --reload --port 8001
   ```

Xem yêu cầu chi tiết và cấu hình cho [backend](../backend/README.md) và [AI Service](../ai-service/README.md). Khi cả ba service đã khởi động thành công, tiếp tục chạy frontend bên dưới.

## Cài đặt và chạy local

Mở terminal tại thư mục `frontend`, sau đó chạy:

```bash
npm ci
npm start
```

Mở [http://localhost:4200](http://localhost:4200). Ứng dụng tự tải lại khi mã nguồn thay đổi.

Các URL API local được cấu hình trong `src/environments/environment.ts`. Nếu chạy backend ở host hoặc port khác, cập nhật cấu hình này trước khi chạy.

## Build

Build mặc định:

```bash
npm run build
```

Build production:

```bash
npm run build -- --prod
```

Build artifacts nằm tại `dist/eoffice-chatbot-ui/`.

## Kiểm thử và lint

```bash
npm test
npm run lint
```

`npm test` chạy unit test bằng Karma; `npm run lint` chạy Angular CLI lint.
