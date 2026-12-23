import { Component, OnDestroy, OnInit } from '@angular/core';
import { HttpErrorResponse } from '@angular/common/http';
import { Subscription } from 'rxjs';
import { AuthService } from '../../../../core/services/auth.service';
import { AuthUser } from '../../../../core/models/auth.models';
import { apiErrorMessage } from '../../../../core/models/api.models';
import { environment } from '../../../../../environments/environment';
import { ChatApiService } from '../../services/chat-api.service';
import { NEW_CHAT, SessionApiService, sessionStorageKey } from '../../services/session-api.service';
import { ChatApiResponse, ChatHistoryMessage, ChatSession } from '../../chat.models';

@Component({
  selector: 'app-chat-container',
  templateUrl: './chat-container.component.html',
  styleUrls: ['./chat-container.component.scss']
})
export class ChatContainerComponent implements OnInit, OnDestroy {
  messages: ChatHistoryMessage[] = [];
  sessions: ChatSession[] = [];
  message = '';
  selectedDocumentName = '';
  isSending = false;
  isLoadingSessions = false;
  sessionsLoadFailed = false;
  isLoadingHistory = false;
  errorMessage = '';
  private sendSubscription: Subscription | null = null;
  /** null = phiên mới chưa gửi tin nào; AI Service tạo phiên khi nhận tin đầu tiên. */
  currentSessionId: number | null = null;

  constructor(
    private authService: AuthService,
    private chatApi: ChatApiService,
    private sessionApi: SessionApiService
  ) {}

  ngOnInit(): void {
    this.loadSessions();
  }

  ngOnDestroy(): void {
    if (this.sendSubscription) {
      this.sendSubscription.unsubscribe();
    }
  }

  get user(): AuthUser | null {
    return this.authService.getUser();
  }

  private get storageKey(): string {
    return sessionStorageKey(this.user);
  }

  loadSessions(): void {
    this.isLoadingSessions = true;
    this.sessionsLoadFailed = false;
    this.sessionApi.list().subscribe(
      (sessions) => {
        this.isLoadingSessions = false;
        this.sessionsLoadFailed = false;
        this.sessions = sessions;
        const stored = localStorage.getItem(this.storageKey);
        if (stored === NEW_CHAT) {
          this.newChat();
          return;
        }
        const storedId = Number(stored);
        const session = sessions.find((s) => s.session_id === storedId) || sessions[0];
        if (session) {
          this.openSession(session);
        } else {
          this.newChat();
        }
      },
      (error: HttpErrorResponse) => {
        this.isLoadingSessions = false;
        this.sessionsLoadFailed = true;
        this.newChat();
        this.errorMessage = this.sessionErrorMessage(error, 'Không thể tải danh sách phiên trò chuyện.');
      }
    );
  }

  /** Mở khung chat trống; chưa gọi API nào cho tới khi gửi tin đầu tiên. */
  newChat(): void {
    this.currentSessionId = null;
    this.messages = [];
    this.isLoadingHistory = false;
    this.errorMessage = '';
    localStorage.removeItem(this.storageKey);
  }

  openSession(session: ChatSession): void {
    if (this.isSending) {
      return;
    }
    this.currentSessionId = session.session_id;
    localStorage.setItem(this.storageKey, String(session.session_id));
    this.messages = [];
    this.isLoadingHistory = true;
    this.errorMessage = '';

    this.sessionApi.getMessages(session.session_id).subscribe(
      (messages) => {
        if (this.currentSessionId !== session.session_id) {
          return;
        }
        this.messages = messages.map((message) => ({
          ...message,
          citations: message.citations || [],
          sources: message.sources || [],
        }));
        this.isLoadingHistory = false;
        this.scrollConversationToBottom();
      },
      (error: HttpErrorResponse) => {
        if (this.currentSessionId !== session.session_id) {
          return;
        }
        this.isLoadingHistory = false;
        if (error.status === 404) {
          this.sessions = this.sessions.filter((item) => item.session_id !== session.session_id);
          this.newChat();
        }
        this.errorMessage = this.sessionErrorMessage(error, 'Không thể tải lịch sử phiên trò chuyện.');
      }
    );
  }

  sendMessage(): void {
    const question = this.message.trim();
    if (!question || this.isSending || this.isLoadingHistory) {
      return;
    }

    this.messages.push({ role: 'user', content: question });
    this.message = '';
    this.isSending = true;
    this.errorMessage = '';
    this.scrollConversationToBottom();

    const request = this.chatApi.send(question, this.currentSessionId).subscribe(
      (res) => {
        this.onAnswer(question, res);
        this.isSending = false;
        this.sendSubscription = null;
        this.scrollConversationToBottom();
      },
      (error: HttpErrorResponse) => {
        this.isSending = false;
        this.sendSubscription = null;
        // Bỏ tin vừa thêm và trả lại ô nhập để người dùng gửi lại
        this.messages.pop();
        this.message = question;

        if (error.status === 404 && this.currentSessionId !== null) {
          // Phiên không còn (hoặc không thuộc user) -> chuyển sang phiên mới
          this.sessions = this.sessions.filter((s) => s.session_id !== this.currentSessionId);
          this.newChat();
          this.message = question;
          this.errorMessage = 'Phiên trò chuyện không còn tồn tại, đã chuyển sang phiên mới. Vui lòng gửi lại.';
        } else if (error.status !== 401) {           // 401 đã được ErrorInterceptor đưa về /login
          this.errorMessage = this.chatErrorMessage(error, 'Không thể kết nối dịch vụ trợ lý.');
        }
        this.scrollConversationToBottom();
      }
    );
    this.sendSubscription = request.closed ? null : request;
  }

  stopResponse(): void {
    if (this.sendSubscription) {
      this.sendSubscription.unsubscribe();
      this.sendSubscription = null;
    }
    this.isSending = false;
    this.errorMessage = 'Đã dừng phản hồi.';
  }

  isUser(chat: ChatHistoryMessage): boolean {
    return (chat.role || chat.senderRole) === 'user';
  }

  /** TODO: gọi API xác nhận/từ chối khi AI Service hỗ trợ pendingAction. */
  onPendingAction(): void {
    this.errorMessage = 'Chức năng xác nhận thao tác chưa được kết nối. Đơn chưa thay đổi.';
    this.scrollConversationToBottom();
  }

  onDocumentSelected(event: Event): void {
    const input = event.target as HTMLInputElement;
    const file = input.files && input.files.length ? input.files[0] : null;
    this.selectedDocumentName = file ? file.name : '';
    input.value = '';
  }

  private onAnswer(question: string, res: ChatApiResponse): void {
    const sessionId = typeof res.sessionId === 'number' ? res.sessionId : res.session_id;
    if (typeof sessionId !== 'number') {
      this.errorMessage = 'Phản hồi trợ lý không có mã phiên hợp lệ.';
      return;
    }

    const now = new Date().toISOString();

    if (this.currentSessionId === null) {
      // Phiên mới do AI Service vừa tạo
      this.currentSessionId = sessionId;
      localStorage.setItem(this.storageKey, String(sessionId));
      this.sessions = [
        { session_id: sessionId, title: question.slice(0, 50), updated_at: now },
        ...this.sessions,
      ];
    } else {
      // Đưa phiên hiện tại lên đầu danh sách
      const current = this.sessions.find((s) => s.session_id === sessionId);
      if (current) {
        current.updated_at = now;
        this.sessions = [current, ...this.sessions.filter((s) => s !== current)];
      }
    }

    this.messages.push({
      message_id: res.messageId !== undefined ? res.messageId : res.message_id,
      role: 'assistant',
      content: res.answer,
      intent: res.intent,
      answerStatus: res.answerStatus,
      citations: res.citations || [],
      sources: res.sources || [],
      pendingAction: res.pendingAction || null,
    });
  }

  /**
   * BE trả url văn bản dạng /api/eoffice/documents/{id}/file: API nội bộ cần X-Service-Key, trình duyệt không mở được.
   * Chỉ tạo liên kết khi url là địa chỉ http(s) đầy đủ; còn lại chỉ hiện tiêu đề.
   */
  canOpenUrl(url?: string | null): boolean {
    return /^https?:\/\//i.test(url || '');
  }

  answerStatusMessage(status?: string | null): string | null {
    switch ((status || '').toLowerCase()) {
      case 'insufficient':
        return 'Chưa tìm thấy đủ thông tin để trả lời chính xác. Bạn có thể bổ sung chi tiết hoặc thử cách hỏi khác.';
      case 'refused':
        return 'Yêu cầu này nằm ngoài phạm vi hỗ trợ của trợ lý eOffice.';
      case 'error':
        return 'Trợ lý gặp sự cố khi xử lý yêu cầu. Vui lòng thử lại sau.';
      default:
        return null;
    }
  }

  private chatErrorMessage(error: HttpErrorResponse, fallback: string): string {
    switch (error.status) {
      case 400:
        return apiErrorMessage(error, 'Yêu cầu không hợp lệ. Vui lòng kiểm tra nội dung và thử lại.');
      case 404:
        return apiErrorMessage(error, 'Không tìm thấy phiên trò chuyện hoặc dữ liệu yêu cầu.');
      case 500:
        return apiErrorMessage(error, 'Máy chủ gặp lỗi khi xử lý yêu cầu. Vui lòng thử lại sau.');
      case 503:
        return apiErrorMessage(error, 'Dịch vụ hiện tạm thời không khả dụng. Vui lòng thử lại sau.');
      default:
        return apiErrorMessage(error, fallback);
    }
  }

  private sessionErrorMessage(error: HttpErrorResponse, fallback: string): string {
    if (error.status === 0) {
      return `Không thể kết nối Chatbot Backend tại ${environment.backendUrl}. Vui lòng khởi động dịch vụ rồi thử lại.`;
    }
    return this.chatErrorMessage(error, fallback);
  }

  private scrollConversationToBottom(): void {
    setTimeout(() => {
      const conversation = document.querySelector('.chat-conversation');
      if (conversation) {
        conversation.scrollTop = conversation.scrollHeight;
      }
    });
  }
}
