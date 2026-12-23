import { HttpErrorResponse } from '@angular/common/http';
import { FormBuilder } from '@angular/forms';
import { Router } from '@angular/router';
import { of, throwError } from 'rxjs';
import { AuthService } from '../../services/auth.service';
import { RegisterComponent } from './register.component';

describe('RegisterComponent', () => {
  let component: RegisterComponent;
  let auth: jasmine.SpyObj<AuthService>;
  let router: jasmine.SpyObj<Router>;
  const valid = {
    fullName: 'Nguyễn Minh Anh',
    username: 'Minh.Anh',
    email: 'ma@bank.local',
    deptId: 2,
    password: 'matkhau123',
    confirmPassword: 'matkhau123',
  };

  beforeEach(() => {
    auth = jasmine.createSpyObj('AuthService', ['register', 'getDepartments']);
    router = jasmine.createSpyObj('Router', ['navigate']);
    auth.getDepartments.and.returnValue(of([{ id: 2, code: 'HR', name: 'Phòng Nhân sự' }]));
    component = new RegisterComponent(new FormBuilder(), auth, router);
    component.ngOnInit();
  });

  it('đăng ký xong chuyển sang trang đăng nhập với tên đăng nhập điền sẵn', () => {
    auth.register.and.returnValue(of({} as any));
    component.form.setValue(valid);
    component.submit();
    expect(auth.register.calls.mostRecent().args[0].username).toBe('minh.anh');
    expect(router.navigate).toHaveBeenCalledWith(['/login'], { queryParams: { registered: 'minh.anh' } });
  });

  it('không gửi khi mật khẩu nhập lại không khớp, kể cả khi sửa mật khẩu sau', () => {
    component.form.setValue(valid);
    component.form.get('password').setValue('matkhau456');
    component.submit();
    expect(component.hasError('confirmPassword', 'mismatch')).toBe(true);
    expect(auth.register).not.toHaveBeenCalled();
  });

  it('hiện thông báo lỗi từ server', () => {
    auth.register.and.returnValue(throwError(new HttpErrorResponse({
      status: 400,
      error: { error: { code: 'VALIDATION_ERROR', message: 'Tên đăng nhập đã được sử dụng.' } },
    })));
    component.form.setValue(valid);
    component.submit();
    expect(component.errorMessage).toBe('Tên đăng nhập đã được sử dụng.');
    expect(component.submitting).toBe(false);
  });
});
