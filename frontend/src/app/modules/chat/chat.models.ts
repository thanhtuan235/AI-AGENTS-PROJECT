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
  url: string;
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
  created_at?: string;
}

/** POST {aiUrl}/chat – trả thẳng object, không bọc envelope. */
export interface ChatApiRequest {
  message: string;
  session_id: number | null;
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
  sources?: ChatSource[];
  trace_id?: string | null;
}
