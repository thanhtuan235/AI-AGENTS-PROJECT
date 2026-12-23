import { Injectable } from '@angular/core';
import { HttpClient, HttpHeaders } from '@angular/common/http';
import { Observable, throwError } from 'rxjs';
import { map, tap } from 'rxjs/operators';
import { environment } from '../../../environments/environment';
import {
  AuthUser,
  Department,
  LoginCredentials,
  LoginResponse,
  RegisteredUser,
  RegisterRequest,
} from '../models/auth.models';
import { ApiEnvelope, SKIP_ERROR_SNACKBAR } from '../models/api.models';

export const TOKEN_KEY = 'token';
export const LOGIN_URL = `${environment.eofficeUrl}/auth/login`;
export const REGISTER_URL = `${environment.eofficeUrl}/auth/register`;
export const DEPARTMENTS_URL = `${environment.eofficeUrl}/auth/departments`;

// Form đăng ký tự hiển thị lỗi -> không bật snackbar trùng
const SILENT = new HttpHeaders({ [SKIP_ERROR_SNACKBAR]: '1' });

@Injectable()
export class AuthService {
  constructor(private readonly http: HttpClient) {}

  /** POST {eofficeUrl}/auth/login -> lưu access_token vào sessionStorage, trả claim đã giải mã. */
  login(credentials: LoginCredentials): Observable<AuthUser> {
    return this.http.post<LoginResponse>(LOGIN_URL, credentials).pipe(
      map((res) => {
        const token = res && res.success && res.data ? res.data.access_token : null;
        if (!token) {
          throw new Error('Phản hồi đăng nhập không có access_token.');
        }
        return token;
      }),
      tap((token) => sessionStorage.setItem(TOKEN_KEY, token)),
      map((token) => this.decodeToken(token))
    );
  }

  /** POST {eofficeUrl}/auth/register -> tạo tài khoản Employee; người dùng đăng nhập lại sau đó. */
  register(request: RegisterRequest): Observable<RegisteredUser> {
    return this.http
      .post<ApiEnvelope<RegisteredUser>>(REGISTER_URL, request, { headers: SILENT })
      .pipe(map((res) => res.data as RegisteredUser));
  }

  getDepartments(): Observable<Department[]> {
    return this.http
      .get<ApiEnvelope<Department[]>>(DEPARTMENTS_URL, { headers: SILENT })
      .pipe(map((res) => res.data || []));
  }

  logout(): void {
    sessionStorage.removeItem(TOKEN_KEY);
  }

  isLoggedIn(): boolean {
    const user = this.getUser();
    return !!user && user.exp * 1000 > Date.now();
  }

  getToken(): string | null {
    return sessionStorage.getItem(TOKEN_KEY);
  }

  getUser(): AuthUser | null {
    const token = this.getToken();
    if (!token) {
      return null;
    }
    try {
      return this.decodeToken(token);
    } catch {
      return null;
    }
  }

  /** Chỉ giải mã để hiển thị/điều hướng; chữ ký do các service phía sau kiểm. */
  decodeToken(token: string): AuthUser {
    const parts = token.split('.');
    if (parts.length !== 3) {
      throw new Error('Invalid JWT token');
    }
    const payload = parts[1].replace(/-/g, '+').replace(/_/g, '/');
    const padded = payload + '='.repeat((4 - (payload.length % 4)) % 4);
    // atob trả chuỗi byte -> decode UTF-8 để tên tiếng Việt (claim "name") không bị lỗi font
    const json = decodeURIComponent(
      Array.prototype.map
        .call(atob(padded), (c: string) => '%' + ('00' + c.charCodeAt(0).toString(16)).slice(-2))
        .join('')
    );
    const claims = JSON.parse(json);
    return {
      sub: String(claims.sub),
      name: claims.name,
      role: claims.role,
      dept_id: claims.dept_id,
      exp: Number(claims.exp),
    };
  }
}
