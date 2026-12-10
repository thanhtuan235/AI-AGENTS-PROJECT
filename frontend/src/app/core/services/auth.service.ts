import { Injectable } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable, throwError } from 'rxjs';
import { map, tap } from 'rxjs/operators';
import { environment } from '../../../environments/environment';
import { AuthUser, LoginCredentials, LoginResponse } from '../models/auth.models';

export const TOKEN_KEY = 'token';
export const LOGIN_URL = `${environment.eofficeUrl}/auth/login`;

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
