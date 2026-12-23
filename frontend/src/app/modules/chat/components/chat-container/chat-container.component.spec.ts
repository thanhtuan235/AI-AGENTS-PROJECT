import { HttpErrorResponse } from '@angular/common/http';
import { of, Subject, throwError } from 'rxjs';
import { AuthService } from '../../../../core/services/auth.service';
import { ChatApiService } from '../../services/chat-api.service';
import { SessionApiService } from '../../services/session-api.service';
import { ChatContainerComponent } from './chat-container.component';

describe('ChatContainerComponent', () => {
  let component: ChatContainerComponent;
  let authService: jasmine.SpyObj<AuthService>;
  let chatApi: jasmine.SpyObj<ChatApiService>;
  let sessionApi: jasmine.SpyObj<SessionApiService>;

  beforeEach(() => {
    localStorage.clear();
    authService = jasmine.createSpyObj('AuthService', ['getUser']);
    chatApi = jasmine.createSpyObj('ChatApiService', ['send']);
    sessionApi = jasmine.createSpyObj('SessionApiService', ['list', 'getMessages']);
    authService.getUser.and.returnValue(null);

    component = new ChatContainerComponent(authService, chatApi, sessionApi);
  });

  it('opens an empty chat instead of the latest session when asked for a new one', () => {
    localStorage.setItem('chat_session_id:anon', 'new');
    sessionApi.list.and.returnValue(of([{ session_id: 3, title: 'Nghỉ phép', updated_at: '' }]));

    component.loadSessions();

    expect(component.currentSessionId).toBeNull();
    expect(sessionApi.getMessages).not.toHaveBeenCalled();
  });

  it('retains citations and answer status when a session history is opened', () => {
    const citation = {
      label: '[1]',
      documentId: 12,
      title: 'Quy định nghỉ phép',
      version: '2026',
      chunkIndex: 2,
      snippet: 'Người lao động được nghỉ phép năm...',
      url: '/documents/12',
    };
    sessionApi.getMessages.and.returnValue(of([{
      message_id: 8,
      senderRole: 'assistant',
      content: 'Chưa đủ dữ liệu.',
      answerStatus: 'Insufficient',
      citations: [citation],
    }]));

    component.openSession({ session_id: 3, title: 'Nghỉ phép', updated_at: '' });

    expect(component.messages[0].answerStatus).toBe('Insufficient');
    expect(component.messages[0].citations).toEqual([citation]);
  });

  it('shows a useful message when the service returns HTTP 400', () => {
    chatApi.send.and.returnValue(throwError(new HttpErrorResponse({ status: 400, statusText: 'Bad Request' })));
    component.message = 'Câu hỏi';

    component.sendMessage();

    expect(component.errorMessage).toContain('Yêu cầu không hợp lệ');
    expect(component.message).toBe('Câu hỏi');
  });

  it('explains when the session backend cannot be reached instead of showing an empty session list', () => {
    sessionApi.list.and.returnValue(throwError(new HttpErrorResponse({ status: 0, statusText: 'Unknown Error' })));

    component.loadSessions();

    expect(component.sessionsLoadFailed).toBe(true);
    expect(component.errorMessage).toContain('Chatbot Backend');
    expect(component.errorMessage).toContain('localhost:5100');
  });

  it('shows a temporary-unavailable message for HTTP 503', () => {
    chatApi.send.and.returnValue(throwError(new HttpErrorResponse({ status: 503, statusText: 'Unavailable' })));
    component.message = 'Câu hỏi';

    component.sendMessage();

    expect(component.errorMessage).toContain('tạm thời không khả dụng');
  });

  it('cancels the active chat request when stopping a response', () => {
    const response = new Subject<any>();
    chatApi.send.and.returnValue(response);
    component.message = 'Câu hỏi';
    component.sendMessage();

    component.stopResponse();

    expect(component.isSending).toBe(false);
    expect(component.errorMessage).toBe('Đã dừng phản hồi.');
    expect(response.observers.length).toBe(0);
    expect(component.messages.map((message) => message.content)).toEqual(['Câu hỏi']);
  });

  it('shows a server-error message for HTTP 500', () => {
    chatApi.send.and.returnValue(throwError(new HttpErrorResponse({ status: 500, statusText: 'Server Error' })));
    component.message = 'Câu hỏi';

    component.sendMessage();

    expect(component.errorMessage).toContain('Máy chủ gặp lỗi');
  });

  it('clears a missing history session and returns to a new chat', () => {
    const session = { session_id: 3, title: 'Phiên cũ', updated_at: '' };
    component.sessions = [session];
    sessionApi.getMessages.and.returnValue(throwError(new HttpErrorResponse({ status: 404, statusText: 'Not Found' })));

    component.openSession(session);

    expect(component.currentSessionId).toBeNull();
    expect(component.sessions).toEqual([]);
    expect(component.errorMessage).toContain('Không tìm thấy phiên trò chuyện');
  });

  it('only links citations that the browser can open', () => {
    expect(component.canOpenUrl('https://eoffice.local/van-ban/1.pdf')).toBe(true);
    expect(component.canOpenUrl('/api/eoffice/documents/1/file')).toBe(false);
    expect(component.canOpenUrl(null)).toBe(false);
  });

  it('explains insufficient and refused answer statuses', () => {
    expect(component.answerStatusMessage('Insufficient')).toContain('Chưa tìm thấy đủ thông tin');
    expect(component.answerStatusMessage('Refused')).toContain('nằm ngoài phạm vi hỗ trợ');
  });
});
