/** Hợp đồng Phase 0 – Chatbot Backend (data trong envelope) và AI Service. */

export interface ChatSession {
  session_id: number;
  title: string;
  created_at?: string;
  updated_at: string;
}

export interface ChatSource {
  title: string;
  url?: string;
  excerpt?: string;
}

/** Citation dùng chung cho response A1 và lịch sử C2. */
export interface ChatCitation {
  label: string;
  documentId: number;
  title: string;
  version: string;
  chunkIndex: number;
  snippet: string;
  url: string | null;
}

export interface ChatHistoryMessage {
  message_id?: number | null;
  role?: 'user' | 'assistant';
  senderRole?: 'user' | 'assistant';
  content: string;
  intent?: string | null;
  answerStatus?: string | null;
  citations?: ChatCitation[];
  sources?: ChatSource[];
  pendingAction?: PendingAction | null;
  created_at?: string;
}

/**
 * Thao tác ghi chờ người dùng xác nhận (HITL, giai đoạn sau).
 * TẠM THỜI: chưa có trong hợp đồng API, chỉnh lại khi AI Service trả pendingAction.
 */
export interface PendingAction {
  title: string;
  statusLabel: string;
  fields: { label: string; value: string }[];
  confirmLabel: string;
  rejectLabel: string;
}

/** POST {aiUrl}/chat – A1, response bọc envelope. */
export interface ChatApiRequest {
  message: string;
  sessionId: number | null;
}

export interface ChatApiResponse {
  messageId?: number | null;
  sessionId?: number;
  message_id?: number | null;
  session_id?: number;
  answer: string;
  intent: string | null;
  routerTier?: string | null;
  router_tier?: string | null;
  answerStatus?: string | null;
  citations?: ChatCitation[];
  latencyMs?: number;
  pendingAction?: PendingAction | null;
  sources?: ChatSource[];
  trace_id?: string | null;
}
