import { ApiEnvelope } from './api.models';

export interface LoginCredentials {
  username: string;
  password: string;
}

/** Claim trong JWT do eOffice Mock cấp (hợp đồng Phase 0). */
export interface AuthUser {
  sub: string;
  name: string;
  role: 'Employee' | 'Manager' | 'Admin' | string;
  dept_id: string | number;
  exp: number;
}

export interface LoginData {
  access_token: string;
  token_type: string;
  expires_in: number;
  user: { id: number; name: string; role: string; dept_id: number };
}

export type LoginResponse = ApiEnvelope<LoginData>;
