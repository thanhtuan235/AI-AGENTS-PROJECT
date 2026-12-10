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

export interface ChatHistoryMessage {
  message_id?: number | null;
  role: 'user' | 'assistant';
  content: string;
  intent?: string | null;
  sources?: ChatSource[];
  created_at?: string;
}

/** POST {aiUrl}/chat – trả thẳng object, không bọc envelope. */
export interface ChatApiRequest {
  message: string;
  session_id: number | null;
}

export interface ChatApiResponse {
  message_id: number | null;
  session_id: number;
  answer: string;
  intent: string | null;
  router_tier: string | null;
  sources: ChatSource[];
  trace_id: string | null;
}
