import { TestBed } from '@angular/core/testing';
import { HttpClientTestingModule, HttpTestingController } from '@angular/common/http/testing';
import { AuthService, LOGIN_URL, REGISTER_URL, TOKEN_KEY } from './auth.service';

/** Tạo JWT giả (chỉ cần phần payload để giải mã; chữ ký do backend kiểm). */
export function fakeJwt(claims: object): string {
  const json = JSON.stringify(claims);
  const utf8 = encodeURIComponent(json).replace(/%([0-9A-F]{2})/g, (_, h) => String.fromCharCode(parseInt(h, 16)));
  const b64 = btoa(utf8).replace(/\+/g, '-').replace(/\//g, '_').replace(/=+$/, '');
  return `eyJhbGciOiJIUzI1NiJ9.${b64}.sig`;
}

const future = () => Math.floor(Date.now() / 1000) + 3600;

describe('AuthService', () => {
  let service: AuthService;
  let http: HttpTestingController;

  beforeEach(() => {
    sessionStorage.clear();
    TestBed.configureTestingModule({
      imports: [HttpClientTestingModule],
      providers: [AuthService],
    });
    service = TestBed.inject(AuthService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('login lưu access_token trong data và trả claim đã giải mã (kể cả tên tiếng Việt)', () => {
    const token = fakeJwt({ sub: '3', name: 'Lê Hoàng An', role: 'Employee', dept_id: '1', exp: future() });
    let name = '';
    service.login({ username: 'dev1', password: '123456' }).subscribe((u) => (name = u.name));

    const req = http.expectOne(LOGIN_URL);
    expect(req.request.method).toBe('POST');
    req.flush({ success: true, data: { access_token: token, token_type: 'Bearer', expires_in: 3600, user: {} }, error: null });

    expect(sessionStorage.getItem(TOKEN_KEY)).toBe(token);
    expect(name).toBe('Lê Hoàng An');
    expect(service.isLoggedIn()).toBe(true);
  });

  it('login sai mật khẩu -> lỗi, không lưu token', () => {
    let failed = false;
    service.login({ username: 'dev1', password: 'sai' }).subscribe({ error: () => (failed = true) });
    http.expectOne(LOGIN_URL).flush(
      { success: false, data: null, error: { code: 'UNAUTHORIZED', message: 'Sai tên đăng nhập hoặc mật khẩu.' } },
      { status: 401, statusText: 'Unauthorized' }
    );
    expect(failed).toBe(true);
    expect(service.getToken()).toBeNull();
  });

  it('register gửi đúng dữ liệu và không tự đăng nhập', () => {
    const body = { username: 'minh.anh', password: 'matkhau123', full_name: 'Nguyễn Minh Anh', email: 'ma@bank.local', dept_id: 2 };
    let role = '';
    service.register(body).subscribe((user) => (role = user.role));

    const req = http.expectOne(REGISTER_URL);
    expect(req.request.body).toEqual(body);
    req.flush({ success: true, data: { id: 6, role: 'Employee' }, error: null }, { status: 201, statusText: 'Created' });

    expect(role).toBe('Employee');
    expect(service.getToken()).toBeNull();
  });

  it('token hết hạn -> isLoggedIn = false', () => {
    sessionStorage.setItem(TOKEN_KEY, fakeJwt({ sub: '3', name: 'A', role: 'Employee', dept_id: 1, exp: 1000 }));
    expect(service.isLoggedIn()).toBe(false);
  });

  it('token hỏng -> getUser = null', () => {
    sessionStorage.setItem(TOKEN_KEY, 'khong-phai-jwt');
    expect(service.getUser()).toBeNull();
    expect(service.isLoggedIn()).toBe(false);
  });

  it('logout xóa token', () => {
    sessionStorage.setItem(TOKEN_KEY, 'x');
    service.logout();
    expect(service.getToken()).toBeNull();
  });
});
