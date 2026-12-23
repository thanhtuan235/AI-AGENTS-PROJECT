import { Component } from '@angular/core';
import { FormBuilder, Validators } from '@angular/forms';
import { ActivatedRoute, Router } from '@angular/router';
import { HttpErrorResponse } from '@angular/common/http';
import { AuthService } from '../../services/auth.service';
import { apiErrorMessage } from '../../models/api.models';

@Component({
  selector: 'app-login',
  templateUrl: './login.component.html',
  styleUrls: ['./login.component.scss'],
})
export class LoginComponent {
  readonly form = this.formBuilder.group({
    username: ['', Validators.required],
    password: ['', Validators.required],
  });
  submitting = false;
  hidePassword = true;
  errorMessage = '';
  /** Vừa đăng ký xong: điền sẵn tên đăng nhập và báo thành công. */
  readonly registeredUsername = this.route.snapshot.queryParamMap.get('registered');

  constructor(
    private readonly formBuilder: FormBuilder,
    private readonly authService: AuthService,
    private readonly router: Router,
    private readonly route: ActivatedRoute
  ) {
    if (this.registeredUsername) {
      this.form.patchValue({ username: this.registeredUsername });
    }
  }

  submit(): void {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }

    this.submitting = true;
    this.errorMessage = '';
    this.authService.login(this.form.value).subscribe(
      () => this.router.navigate(['/chat']),
      (error: HttpErrorResponse) => {
        this.submitting = false;
        this.errorMessage = apiErrorMessage(error, 'Tên đăng nhập hoặc mật khẩu không đúng.');
      }
    );
  }
}
