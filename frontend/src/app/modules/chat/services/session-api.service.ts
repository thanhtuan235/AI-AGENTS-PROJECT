import { Injectable } from '@angular/core';
import { HttpClient, HttpHeaders } from '@angular/common/http';
import { Observable } from 'rxjs';
import { map } from 'rxjs/operators';
import { environment } from '../../../../environments/environment';
import { ApiEnvelope } from '../../../core/models/api.models';
import { AuthUser } from '../../../core/models/auth.models';
import { ChatCitation, ChatHistoryMessage, ChatSession } from '../chat.models';
import { SKIP_ERROR_SNACKBAR } from '../../../core/interceptors/error.interceptor';

interface ChatSessionResponse {
  sessionId: number;
  title: string;
  lastActiveAt: string;
}

/** C2: BE trả camelCase. */
interface ChatMessageResponse {
  messageId: number;
  senderRole: 'user' | 'assistant';
  content: string;
  intent: string | null;
  answerStatus: string | null;
  citations: ChatCitation[];
  createdAt: string;
}

/** Giá trị báo trang chat mở khung trống thay vì phiên gần nhất. */
export const NEW_CHAT = 'new';

/** Mỗi người dùng nhớ phiên đang mở riêng. */
export function sessionStorageKey(user: AuthUser | null): string {
  return `chat_session_id:${user ? user.sub : 'anon'}`;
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
      .get<ApiEnvelope<ChatMessageResponse[]>>(`${this.baseUrl}/${sessionId}/messages`, { headers: SILENT })
      .pipe(map((res) => (res.data || []).map((message) => ({
        message_id: message.messageId,
        senderRole: message.senderRole,
        content: message.content,
        intent: message.intent,
        answerStatus: message.answerStatus,
        citations: message.citations || [],
        created_at: message.createdAt,
      }))));
  }
}
