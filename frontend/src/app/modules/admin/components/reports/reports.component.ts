import { Component } from '@angular/core';

/** Khung giao diện, chưa nối API. */
@Component({
  selector: 'app-reports',
  templateUrl: './reports.component.html',
  styleUrls: ['./reports.component.scss'],
})
export class ReportsComponent {
  // TODO: thay bằng API thống kê của Chatbot Backend
  readonly metrics = ['Tổng số câu hỏi', 'Tỷ lệ trả lời được', 'Thời gian phản hồi trung bình', 'Phản hồi tích cực'];
  readonly panels = ['Số câu hỏi theo ngày', 'Phân bố theo luồng xử lý (FAQ, RAG, khác)', 'Câu hỏi chưa đủ dữ liệu', 'Phản hồi gần đây'];
}
