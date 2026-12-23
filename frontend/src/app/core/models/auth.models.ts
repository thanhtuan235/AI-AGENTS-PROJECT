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

/** POST /auth/register – vai trò do server gán (Employee). */
export interface RegisterRequest {
  username: string;
  password: string;
  full_name: string;
  email: string;
  dept_id: number;
}

export interface RegisteredUser {
  id: number;
  username: string;
  name: string;
  email: string;
  role: string;
  dept_id: number;
  dept_name: string;
}

export interface Department {
  id: number;
  code: string;
  name: string;
}

export const ADMIN_MENU_ROLES = ['Admin'];

export type LoginResponse = ApiEnvelope<LoginData>;
