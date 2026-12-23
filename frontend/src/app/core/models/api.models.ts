import { HttpErrorResponse } from '@angular/common/http';

/**
 * Định dạng phản hồi chung của eOffice Mock và Chatbot Backend:
 * { success, data, error: { code, message } }
 */
export interface ApiError {
  code: 'VALIDATION_ERROR' | 'NOT_FOUND' | 'PERMISSION_DENIED' | 'UNAUTHORIZED' | 'INTERNAL_ERROR' | string;
  message: string;
}

export interface ApiEnvelope<T> {
  success: boolean;
  data: T | null;
  error: ApiError | null;
}

/**
 * Gắn header này khi component tự hiển thị lỗi (vd. khung chat) -> ErrorInterceptor không bật snackbar.
 * Header bị gỡ trước khi gửi đi. 401 vẫn luôn đưa về /login.
 */
export const SKIP_ERROR_SNACKBAR = 'X-Skip-Error-Snackbar';

/** Lấy thông báo lỗi người dùng đọc được từ HttpErrorResponse (cả 3 service dùng chung định dạng). */
export function apiErrorMessage(error: HttpErrorResponse | null | undefined, fallback: string): string {
  if (!error) {
    return fallback;
  }
  if (error.status === 0) {
    return 'Không kết nối được máy chủ. Vui lòng kiểm tra lại dịch vụ.';
  }
  const body = error.error;
  return (body && body.error && body.error.message) || fallback;
}
