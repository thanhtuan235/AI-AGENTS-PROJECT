import { TestBed } from '@angular/core/testing';
import { HTTP_INTERCEPTORS, HttpClient, HttpHeaders } from '@angular/common/http';
import { HttpClientTestingModule, HttpTestingController } from '@angular/common/http/testing';
import { Router } from '@angular/router';
import { MatSnackBar } from '@angular/material/snack-bar';
import { environment } from '../../../environments/environment';
import { AuthService, TOKEN_KEY } from '../services/auth.service';
import { JwtInterceptor } from './jwt.interceptor';
import { ErrorInterceptor, SKIP_ERROR_SNACKBAR } from './error.interceptor';

describe('JwtInterceptor + ErrorInterceptor', () => {
  let http: HttpClient;
  let ctrl: HttpTestingController;
  let router: jasmine.SpyObj<Router>;
  let snackBar: jasmine.SpyObj<MatSnackBar>;

  beforeEach(() => {
    sessionStorage.clear();
    sessionStorage.setItem(TOKEN_KEY, 'abc.def.ghi');
    router = jasmine.createSpyObj('Router', ['navigate']);
    snackBar = jasmine.createSpyObj('MatSnackBar', ['open']);

    TestBed.configureTestingModule({
      imports: [HttpClientTestingModule],
      providers: [
        AuthService,
        { provide: Router, useValue: router },
        { provide: MatSnackBar, useValue: snackBar },
        { provide: HTTP_INTERCEPTORS, useClass: JwtInterceptor, multi: true },
        { provide: HTTP_INTERCEPTORS, useClass: ErrorInterceptor, multi: true },
      ],
    });
    http = TestBed.inject(HttpClient);
    ctrl = TestBed.inject(HttpTestingController);
  });

  afterEach(() => ctrl.verify());

  it('gắn Bearer cho 3 service nội bộ', () => {
    http.get(`${environment.backendUrl}/api/chatbot/sessions`).subscribe();
    const req = ctrl.expectOne(`${environment.backendUrl}/api/chatbot/sessions`);
    expect(req.request.headers.get('Authorization')).toBe('Bearer abc.def.ghi');
    req.flush({});
  });

  it('không gắn token cho URL bên ngoài', () => {
    http.get('https://example.com/x').subscribe();
    const req = ctrl.expectOne('https://example.com/x');
    expect(req.request.headers.has('Authorization')).toBe(false);
    req.flush({});
  });

  it('401 -> đăng xuất và về /login', () => {
    http.get(`${environment.aiUrl}/chat`).subscribe({ error: () => {} });
    ctrl.expectOne(`${environment.aiUrl}/chat`).flush(
      { success: false, data: null, error: { code: 'UNAUTHORIZED', message: 'x' } },
      { status: 401, statusText: 'Unauthorized' }
    );
    expect(sessionStorage.getItem(TOKEN_KEY)).toBeNull();
    expect(router.navigate).toHaveBeenCalledWith(['/login'], { queryParams: { expired: 1 } });
  });

  it('lỗi khác -> snackbar hiện error.message của định dạng chung', () => {
    http.get(`${environment.backendUrl}/api/requests/9`).subscribe({ error: () => {} });
    ctrl.expectOne(`${environment.backendUrl}/api/requests/9`).flush(
      { success: false, data: null, error: { code: 'NOT_FOUND', message: 'Không tìm thấy yêu cầu phù hợp.' } },
      { status: 404, statusText: 'Not Found' }
    );
    expect(snackBar.open).toHaveBeenCalledWith('Không tìm thấy yêu cầu phù hợp.', 'Đóng', jasmine.any(Object));
    expect(router.navigate).not.toHaveBeenCalled();
  });

  it('header SKIP_ERROR_SNACKBAR -> không snackbar, header bị gỡ trước khi gửi', () => {
    const headers = new HttpHeaders({ [SKIP_ERROR_SNACKBAR]: '1' });
    http.get(`${environment.aiUrl}/chat`, { headers }).subscribe({ error: () => {} });
    const req = ctrl.expectOne(`${environment.aiUrl}/chat`);
    expect(req.request.headers.has(SKIP_ERROR_SNACKBAR)).toBe(false);
    req.flush({ success: false, error: { code: 'INTERNAL_ERROR', message: 'x' } }, { status: 500, statusText: 'Error' });
    expect(snackBar.open).not.toHaveBeenCalled();
  });
});
