import { Component, OnInit } from '@angular/core';
import { HttpErrorResponse } from '@angular/common/http';
import { Router } from '@angular/router';
import { AuthService } from '../../../../core/services/auth.service';
import { AuthUser } from '../../../../core/models/auth.models';
import { apiErrorMessage } from '../../../../core/models/api.models';
import { ChatApiService } from '../../services/chat-api.service';
import { SessionApiService } from '../../services/session-api.service';
import { ChatApiResponse, ChatHistoryMessage, ChatSession } from '../../chat.models';

@Component({
  selector: 'app-chat-container',
  templateUrl: './chat-container.component.html',
  styleUrls: ['./chat-container.component.scss']
})
export class ChatContainerComponent implements OnInit {
  messages: ChatHistoryMessage[] = [];
  sessions: ChatSession[] = [];
  message = '';
  isSending = false;
  isLoadingHistory = false;
  errorMessage = '';
  /** null = phiên mới chưa gửi tin nào; AI Service tạo phiên khi nhận tin đầu tiên. */
  currentSessionId: number | null = null;

  constructor(
    private authService: AuthService,
    private router: Router,
    private chatApi: ChatApiService,
    private sessionApi: SessionApiService
  ) {}

  ngOnInit(): void {
    this.loadSessions();
  }

  get user(): AuthUser | null {
    return this.authService.getUser();
  }

  /** Mỗi người dùng nhớ phiên đang mở riêng (tải lại trang vẫn mở đúng phiên). */
  private get storageKey(): string {
    return `chat_session_id:${this.user ? this.user.sub : 'anon'}`;
  }

  logout(): void {
    this.authService.logout();
    this.router.navigate(['/login']);
  }

  loadSessions(): void {
    this.sessionApi.list().subscribe(
      (sessions) => {
        this.sessions = sessions;
        const storedId = Number(localStorage.getItem(this.storageKey));
        const session = sessions.find((s) => s.session_id === storedId) || sessions[0];
        if (session) {
          this.openSession(session);
        } else {
          this.newChat();
        }
      },
      (error: HttpErrorResponse) => {
        this.errorMessage = apiErrorMessage(error, 'Không thể tải danh sách phiên trò chuyện.');
        this.newChat();
      }
    );
  }

  /** Mở khung chat trống; chưa gọi API nào cho tới khi gửi tin đầu tiên. */
  newChat(): void {
    this.currentSessionId = null;
    this.messages = [];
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
        this.messages = messages;
        this.isLoadingHistory = false;
        this.scrollConversationToBottom();
      },
      (error: HttpErrorResponse) => {
        this.errorMessage = apiErrorMessage(error, 'Không thể tải lịch sử phiên trò chuyện.');
        this.isLoadingHistory = false;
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

    this.chatApi.send(question, this.currentSessionId).subscribe(
      (res) => {
        this.onAnswer(question, res);
        this.isSending = false;
        this.scrollConversationToBottom();
      },
      (error: HttpErrorResponse) => {
        this.isSending = false;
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
          this.errorMessage = apiErrorMessage(error, 'Không thể kết nối dịch vụ trợ lý.');
        }
        this.scrollConversationToBottom();
      }
    );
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
      citations: res.citations || [],
      sources: res.sources || [],
    });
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
