import { TestBed } from '@angular/core/testing';
import { HttpClientTestingModule, HttpTestingController } from '@angular/common/http/testing';
import { environment } from '../../../../environments/environment';
import { ChatHistoryMessage, ChatSession } from '../chat.models';
import { SessionApiService } from './session-api.service';

describe('SessionApiService', () => {
  let service: SessionApiService;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      imports: [HttpClientTestingModule],
      providers: [SessionApiService],
    });
    service = TestBed.inject(SessionApiService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('maps the backend camelCase session fields to the chat model', () => {
    let sessions: ChatSession[] | undefined;
    service.list().subscribe((result) => sessions = result);

    const request = http.expectOne(`${environment.backendUrl}/api/chatbot/sessions`);
    request.flush({
      success: true,
      data: [{ sessionId: 42, title: 'Nghỉ phép', lastActiveAt: '2026-12-18T07:00:00Z' }],
      error: null,
    });

    expect(sessions).toEqual([{
      session_id: 42,
      title: 'Nghỉ phép',
      updated_at: '2026-12-18T07:00:00Z',
    }]);
  });

  it('maps the backend camelCase message fields to the chat model', () => {
    let messages: ChatHistoryMessage[] | undefined;
    service.getMessages(42).subscribe((result) => messages = result);

    http.expectOne(`${environment.backendUrl}/api/chatbot/sessions/42/messages`).flush({
      success: true,
      data: [{
        messageId: 8,
        senderRole: 'assistant',
        content: 'Chưa đủ dữ liệu.',
        intent: 'rag',
        answerStatus: 'Insufficient',
        citations: [],
        createdAt: '2026-12-18T07:00:00Z',
      }],
      error: null,
    });

    expect(messages).toEqual([{
      message_id: 8,
      senderRole: 'assistant',
      content: 'Chưa đủ dữ liệu.',
      intent: 'rag',
      answerStatus: 'Insufficient',
      citations: [],
      created_at: '2026-12-18T07:00:00Z',
    }]);
  });
});
