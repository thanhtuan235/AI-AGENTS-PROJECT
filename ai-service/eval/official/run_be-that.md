# ĐÁNH GIÁ AI SERVICE

Thời điểm: 2026-12-16 08:21 · Chế độ: BE thật (USE_MOCK=false)

## Môi trường đo

| Mục | Giá trị |
|---|---|
| CPU / RAM máy | AMD64 Family 25 Model 68 Stepping 1, AuthenticAMD · 6 nhân/12 luồng · RAM 15.2 GB |
| GPU (nếu có) | NVIDIA GeForce RTX 3050 Laptop GPU, 4096 MiB |
| LLM | qwen2.5:3b (Ollama) |
| Embedding model | bge-m3 (Ollama) |
| Vector store | SQL Server 2025 – DocumentChunk (VECTOR(1024)) |
| Số tài liệu / số chunk | 12 / 58 |
| Số câu trong bộ test | 80 |
| top-k | FAQ top-3 · RAG lấy 8, đưa 4 chunk vào ngữ cảnh |

## Kết quả

| Chỉ số | Cách tính | Kết quả | Ghi chú |
|---|---|---|---|
| Độ chính xác Router | Số câu route đúng / tổng số câu | 98.8% | intent đúng; tầng đúng 78.8%; trạng thái đúng 96.2% |
| Độ chính xác câu trả lời | Chấm tay ~30 câu: đúng / tổng | (chấm tay) | tự động theo key_facts: 85.0% trên 60 câu |
| Tỷ lệ trích dẫn đúng | Số câu RAG có citation trỏ đúng doc / số câu RAG | 100.0% | 21 câu RAG có tài liệu đúng |
| Thời gian phản hồi p50 (ms) | Trung vị latency_ms toàn bộ câu | 1.198 | |
| Thời gian phản hồi p95 (ms) | Phân vị 95 latency_ms | 2.079 | |
| Latency trung bình FAQ (ms) | Trung bình các câu route=faq | 1.160 | |
| Latency trung bình RAG (ms) | Trung bình các câu route=rag | 1.522 | |
| Tỷ lệ trả lời không có căn cứ | Câu đã trả lời nhưng lẽ ra phải Insufficient/Refused, hoặc RAG trích sai tài liệu / số câu đã trả lời | 4.5% | 3/67 câu; mục tiêu ≤ 10% |
| RAM tối đa (MB) | psutil khi chạy Ollama + AI service | 197 | RAM tiến trình (không gồm VRAM); VRAM GPU tối đa 3.337 MB (model chạy trên GPU) |
| CPU trung bình (%) | psutil | 36.5 | toàn máy |

Lỗi (HTTP ≠ 200 hoặc Error): 0/80

## Thời gian phản hồi theo luồng (so với mục tiêu Mục 4.2.2)

| Luồng | Số câu | p50 (ms) | p95 (ms) | Mục tiêu |
|---|---|---|---|---|
| FAQ khớp trực tiếp (FaqDirect) | 32 | 828 | 1.652 | ≤ 2.000 ms |
| FAQ tổng hợp qua LLM (FaqSynthesized) | 6 | 1.717 | 3.302 | p95 ≤ 8.000 ms |
| RAG có trả lời (Answered) | 25 | 1.544 | 1.924 | p95 ≤ 15.000 ms |
| Thiếu căn cứ (Insufficient) | 3 | 1.392 | 1.463 | – |
| Từ chối (Refused) | 10 | 888 | 936 | – |
| Chào hỏi (greeting) | 4 | 876 | 9.143 | – |

## Theo nhóm câu (route + trạng thái đúng)

| Nhóm | Đúng / tổng |
|---|---|
| faq | 34/35 |
| greeting | 4/4 |
| insufficient | 2/3 |
| out_of_scope | 10/10 |
| permission | 3/5 |
| rag | 21/21 |
| version | 2/2 |

## Câu sai (để phân tích)

| ID | Câu hỏi | Kỳ vọng | Thực tế |
|---|---|---|---|
| T030 | Tôi cần quyền vào hệ thống core banking thì xin ở đâu? | faq/FaqDirect | rag/llm/Answered |
| T061 | Mua thiết bị CNTT 50 triệu thì ai phê duyệt? | rag/Insufficient | rag/llm/Answered |
| T065 | Hạn mức duyệt mua sắm thiết bị CNTT là bao nhiêu? | rag/Insufficient | rag/llm/Answered |
| T069 | Mức lương khởi điểm của nhân viên mới là bao nhiêu? | rag/Insufficient | rag/llm/Answered |
