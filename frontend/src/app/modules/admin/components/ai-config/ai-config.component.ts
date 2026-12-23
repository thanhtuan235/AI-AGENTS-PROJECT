import { Component } from '@angular/core';

/** Khung giao diện, chưa nối API. Giá trị mẫu theo .env.example và báo cáo. */
@Component({
  selector: 'app-ai-config',
  templateUrl: './ai-config.component.html',
  styleUrls: ['./ai-config.component.scss'],
})
export class AiConfigComponent {
  // TODO: thay bằng API cấu hình AI và nhật ký của Chatbot Backend
  readonly services = [
    { label: 'Mô hình ngôn ngữ', value: 'Ollama · qwen2.5:3b' },
    { label: 'Mô hình embedding', value: 'bge-m3 · 1024 chiều' },
    { label: 'Kho vector', value: 'SQL Server 2025' },
    { label: 'Nghiệp vụ', value: 'eOffice Mock' },
  ];
  readonly parameters = [
    { label: 'Số đoạn truy xuất (RAG)', value: '8' },
    { label: 'Số FAQ so khớp', value: '3' },
    { label: 'Ngưỡng FAQ cao', value: '0.85' },
    { label: 'Ngưỡng FAQ thấp', value: '0.68' },
  ];
  readonly tools = [
    { name: 'search_documents', description: 'Tìm kiếm văn bản nội bộ', enabled: true },
    { name: 'text_to_sql_query', description: 'Truy vấn thống kê chỉ đọc', enabled: false },
    { name: 'create_request', description: 'Tạo yêu cầu, cần xác nhận', enabled: false },
    { name: 'approve_request', description: 'Duyệt yêu cầu, cần xác nhận', enabled: false },
  ];
  readonly views = ['vw_RequestStats', 'vw_RequestStatusTimeline', 'vw_DocumentCatalog', 'vw_FormCatalog'];
}
