import { Injectable } from '@angular/core';
import { HttpClient, HttpHeaders } from '@angular/common/http';
import { Observable } from 'rxjs';
import { map } from 'rxjs/operators';
import { environment } from '../../../../environments/environment';
import { ApiEnvelope } from '../../../core/models/api.models';
import { ChatHistoryMessage, ChatSession } from '../chat.models';
import { SKIP_ERROR_SNACKBAR } from '../../../core/interceptors/error.interceptor';

interface ChatSessionResponse {
  sessionId: number;
  title: string;
  lastActiveAt: string;
}

/** Phiên chat ở Chatbot Backend (5100). Chỉ đọc: tạo phiên + lưu tin do AI Service làm. */

// Khung chat tự hiển thị lỗi -> không bật snackbar trùng
const SILENT = new HttpHeaders({ [SKIP_ERROR_SNACKBAR]: '1' });

@Injectable()
export class SessionApiService {
  private readonly baseUrl = `${environment.backendUrl}/api/chatbot/sessions`;

  constructor(private http: HttpClient) {}

  list(): Observable<ChatSession[]> {
    return this.http
      .get<ApiEnvelope<ChatSessionResponse[]>>(this.baseUrl, { headers: SILENT })
      .pipe(map((res) => (res.data || []).map((session) => ({
        session_id: session.sessionId,
        title: session.title,
        updated_at: session.lastActiveAt,
      }))));
  }

  getMessages(sessionId: number): Observable<ChatHistoryMessage[]> {
    return this.http
      .get<ApiEnvelope<ChatHistoryMessage[]>>(`${this.baseUrl}/${sessionId}/messages`, { headers: SILENT })
      .pipe(map((res) => res.data || []));
  }
}
