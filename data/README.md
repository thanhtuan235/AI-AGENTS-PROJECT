# Dữ liệu mẫu (D1 – Phase 0)

Dữ liệu **giả lập** cho Phase 1 (FAQ) và Phase 2 (RAG). Tổ chức hư cấu: *Ngân hàng TMCP Demo (DemoBank)*.
Không dùng tài liệu nội bộ thật; mỗi văn bản có dòng ghi chú "Tài liệu giả lập phục vụ đồ án".

```
data/
├── documents/          # 13 văn bản quy định (3 PDF + 10 DOCX), mỗi "Điều" là một heading
├── documents.csv       # metadata của từng văn bản
└── faq_seed.csv        # 30 FAQ
backend/EOffice.Mock/wwwroot/forms/   # 3 biểu mẫu tải về (link trả ở GET /eoffice/forms/{type})
```

## documents.csv

| Cột | Ý nghĩa |
|---|---|
| `doc_code` | Mã văn bản, FAQ tham chiếu qua `source_doc` |
| `file_name` | Tên file trong `documents/` |
| `title`, `summary` | Tiêu đề, tóm tắt ngắn |
| `category` | `NhanSu`, `HanhChinh` (đã có trong seed Mock), `CongNghe` (chưa có, thêm khi nạp) |
| `version`, `effective_date` | Phiên bản, ngày hiệu lực (YYYY-MM-DD) |
| `issuing_unit` | Đơn vị ban hành (văn bản) |
| `department_code` | Mã phòng ban trong seed Mock: `HR`, `IT` |
| `access_level` | `Public` / `Internal` / `Restricted` – cùng giá trị với `Documents.AccessLevel` và `Faqs.AccessLevel` |
| `allowed_roles` | Chỉ với `Restricted`: vai trò được xem, cách nhau bằng `;` (`Manager;Admin`) |
| `status` | `Active` / `Inactive` |

Phân bố: 3 Public, 8 Internal, 2 Restricted; 12 Active, 1 Inactive.

Hai file khớp với `FileUrl` đang có trong `DataSeeder` của Mock: `quy-dinh-nghi-phep-2026.pdf`, `quy-che-mua-sam-cntt.pdf`.

## faq_seed.csv

| Cột | Map sang bảng `Faqs` (ChatbotDb) |
|---|---|
| `faq_id` | – (mã tham chiếu) |
| `question` | `Question` |
| `variants_json` | `VariantsJson` (mảng JSON 2–3 cách hỏi khác) |
| `answer` | `Answer` |
| `topic` | `Topic` |
| `access_level` | `AccessLevel` |
| `status`, `version` | `Status`, `Version` |
| `source_doc` | – (mã văn bản nguồn trong `documents.csv`) |

Chủ đề: nghỉ phép (7), công tác (4), mua sắm (4), thanh toán (3), phòng họp (3), tài khoản (3),
nội quy (2), thiết bị (2), bảo mật (1), eOffice (1). Đáp án lấy đúng số liệu từ văn bản nguồn.

## Ca kiểm thử gợi ý

- **Phân quyền:** `QC-HC-02` (hạn mức mua sắm) và `QC-NS-12` (đánh giá, khen thưởng) là `Restricted`,
  chỉ `Manager;Admin`. Nhân viên hỏi "hạn mức mua sắm" không được thấy nội dung; trưởng phòng thì được.
  FAQ `FAQ-018` cũng `Restricted`.
- **Phiên bản:** `QD-NS-01-2025` là bản cũ (`Inactive`, chuyển phép đến 30/6; báo trước 3 ngày)
  mâu thuẫn với bản 2026 (31/3; 5 ngày). RAG chỉ được trả lời theo bản `Active`.
- **Câu không có dữ liệu:** "chính sách làm việc từ xa", "mức lương khởi điểm" → trả lời không có thông tin.

## Đọc nhanh bằng Python

```python
import csv, json
faqs = list(csv.DictReader(open("data/faq_seed.csv", encoding="utf-8")))
variants = json.loads(faqs[0]["variants_json"])
```

CSV mã hóa UTF-8 (không BOM). Mở bằng Excel: Data → From Text/CSV → chọn UTF-8.
