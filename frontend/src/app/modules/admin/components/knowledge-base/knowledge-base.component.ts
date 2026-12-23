import { Component } from '@angular/core';

/** Khung giao diện, chưa nối API. Dữ liệu mẫu lấy từ data/documents.csv. */
@Component({
  selector: 'app-knowledge-base',
  templateUrl: './knowledge-base.component.html',
  styleUrls: ['./knowledge-base.component.scss'],
})
export class KnowledgeBaseComponent {
  // TODO: thay bằng API danh sách KnowledgeDocument của Chatbot Backend
  readonly documents = [
    {
      code: 'QD-NS-01', title: 'Quy định nghỉ phép và chế độ phúc lợi 2026',
      version: '1.0', effective: '01/01/2026', access: 'Nội bộ', status: 'Đã lập chỉ mục', badge: 'ok',
    },
    {
      code: 'QC-HC-02', title: 'Quy chế hạn mức phê duyệt mua sắm thiết bị CNTT',
      version: '1.0', effective: '01/01/2026', access: 'Trưởng phòng, Quản trị', status: 'Đã lập chỉ mục', badge: 'ok',
    },
    {
      code: 'QD-HC-04', title: 'Quy định công tác phí trong nước',
      version: '2.0', effective: '01/03/2026', access: 'Nội bộ', status: 'Đang lập chỉ mục', badge: 'warn',
    },
    {
      code: 'QD-NS-01-2025', title: 'Quy định nghỉ phép 2025',
      version: '0.9', effective: '01/01/2025', access: 'Nội bộ', status: 'Ngưng sử dụng', badge: '',
    },
  ];
}
