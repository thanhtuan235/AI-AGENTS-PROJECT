import { Injectable } from '@angular/core';
import { HttpClient, HttpHeaders } from '@angular/common/http';
import { Observable } from 'rxjs';
import { environment } from '../../../../environments/environment';
import { ChatApiRequest, ChatApiResponse } from '../chat.models';
import { SKIP_ERROR_SNACKBAR } from '../../../core/interceptors/error.interceptor';

// Khung chat tự hiển thị lỗi -> không bật snackbar trùng
const SILENT = new HttpHeaders({ [SKIP_ERROR_SNACKBAR]: '1' });

@Injectable()
export class ChatApiService {
  constructor(private http: HttpClient) {}

  /**
   * sessionId = null -> AI Service tự tạo phiên mới và trả session_id.
   * AI Service tự lưu cả tin người dùng lẫn câu trả lời qua Backend.
   */
  send(message: string, sessionId: number | null): Observable<ChatApiResponse> {
    const body: ChatApiRequest = { message, session_id: sessionId };
    return this.http.post<ChatApiResponse>(`${environment.aiUrl}/chat`, body, { headers: SILENT });
  }
}
