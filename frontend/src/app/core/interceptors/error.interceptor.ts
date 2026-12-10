import { Injectable } from '@angular/core';
import {
  HttpErrorResponse,
  HttpEvent,
  HttpHandler,
  HttpInterceptor,
  HttpRequest,
} from '@angular/common/http';
import { Router } from '@angular/router';
import { MatSnackBar } from '@angular/material/snack-bar';
import { Observable, throwError } from 'rxjs';
import { catchError } from 'rxjs/operators';
import { AuthService, LOGIN_URL } from '../services/auth.service';
import { apiErrorMessage } from '../models/api.models';

/**
 * Gắn header này khi component tự hiển thị lỗi (vd. khung chat) -> interceptor không bật snackbar.
 * Header bị gỡ trước khi gửi đi. 401 vẫn luôn đưa về /login.
 */
export const SKIP_ERROR_SNACKBAR = 'X-Skip-Error-Snackbar';

/**
 * 401 -> đăng xuất + về /login. Lỗi khác: hiện error.message (định dạng chung) bằng snackbar.
 * Riêng request đăng nhập: để LoginComponent tự hiển thị lỗi, không điều hướng/snackbar trùng.
 */
@Injectable()
export class ErrorInterceptor implements HttpInterceptor {
  constructor(
    private readonly authService: AuthService,
    private readonly router: Router,
    private readonly snackBar: MatSnackBar
  ) {}

  intercept(request: HttpRequest<unknown>, next: HttpHandler): Observable<HttpEvent<unknown>> {
    const silent = request.headers.has(SKIP_ERROR_SNACKBAR);
    if (silent) {
      request = request.clone({ headers: request.headers.delete(SKIP_ERROR_SNACKBAR) });
    }
    return next.handle(request).pipe(
      catchError((error: HttpErrorResponse) => {
        if (request.url === LOGIN_URL) {
          return throwError(error);
        }

        if (error.status === 401) {
          this.authService.logout();
          this.router.navigate(['/login'], { queryParams: { expired: 1 } });
          this.snackBar.open('Phiên đăng nhập đã hết hạn, vui lòng đăng nhập lại.', 'Đóng', { duration: 4000 });
        } else if (!silent) {
          this.snackBar.open(apiErrorMessage(error, 'Hệ thống gặp lỗi, vui lòng thử lại sau.'), 'Đóng', {
            duration: 4000,
          });
        }
        return throwError(error);
      })
    );
  }
}
