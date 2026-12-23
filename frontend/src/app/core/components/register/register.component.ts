import { Component, OnInit } from '@angular/core';
import { AbstractControl, FormBuilder, ValidationErrors, Validators } from '@angular/forms';
import { Router } from '@angular/router';
import { HttpErrorResponse } from '@angular/common/http';
import { AuthService } from '../../services/auth.service';
import { Department } from '../../models/auth.models';
import { apiErrorMessage } from '../../models/api.models';

/** Lỗi đặt trên ô "Nhập lại mật khẩu" để mat-error hiển thị đúng chỗ. */
export function matchPassword(control: AbstractControl): ValidationErrors | null {
  const password = control.parent && control.parent.get('password');
  return password && control.value && control.value !== password.value ? { mismatch: true } : null;
}

@Component({
  selector: 'app-register',
  templateUrl: './register.component.html',
  styleUrls: ['../login/login.component.scss'],
})
export class RegisterComponent implements OnInit {
  /** Quy tắc giống POST /auth/register của eOffice Mock; server vẫn kiểm tra lại. */
  readonly form = this.formBuilder.group({
    fullName: ['', [Validators.required, Validators.pattern(/^\s*\S+(\s+\S+)+\s*$/)]],
    username: ['', [Validators.required, Validators.pattern(/^\s*[A-Za-z0-9][A-Za-z0-9._-]{2,49}\s*$/)]],
    email: ['', [Validators.required, Validators.pattern(/^\s*[^@\s]+@[^@\s]+\.[^@\s]+\s*$/)]],
    deptId: [null, Validators.required],
    password: ['', [Validators.required, Validators.minLength(8)]],
    confirmPassword: ['', [Validators.required, matchPassword]],
  });
  departments: Department[] = [];
  departmentsFailed = false;
  submitting = false;
  hidePassword = true;
  errorMessage = '';

  constructor(
    private readonly formBuilder: FormBuilder,
    private readonly authService: AuthService,
    private readonly router: Router
  ) {}

  ngOnInit(): void {
    this.form.get('password').valueChanges.subscribe(() =>
      this.form.get('confirmPassword').updateValueAndValidity()
    );
    this.loadDepartments();
  }

  loadDepartments(): void {
    this.departmentsFailed = false;
    this.authService.getDepartments().subscribe(
      (departments) => (this.departments = departments),
      () => (this.departmentsFailed = true)
    );
  }

  hasError(field: string, error: string): boolean {
    return this.form.get(field).hasError(error);
  }

  submit(): void {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }

    const value = this.form.value;
    const username = value.username.trim().toLowerCase();
    this.submitting = true;
    this.errorMessage = '';
    this.authService
      .register({
        username,
        password: value.password,
        full_name: value.fullName.trim(),
        email: value.email.trim(),
        dept_id: value.deptId,
      })
      .subscribe(
        () => this.router.navigate(['/login'], { queryParams: { registered: username } }),
        (error: HttpErrorResponse) => {
          this.submitting = false;
          this.errorMessage = apiErrorMessage(error, 'Không thể đăng ký tài khoản. Vui lòng thử lại sau.');
        }
      );
  }
}
