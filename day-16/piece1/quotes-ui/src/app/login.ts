import { Component, inject, signal } from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router } from '@angular/router';
import { AppError } from './app-error';
import { AuthService } from './auth.service';

@Component({
  selector: 'app-login',
  imports: [ReactiveFormsModule],
  templateUrl: './login.html',
  styleUrl: './login.css',
})
export class Login {
  private readonly authService = inject(AuthService);
  private readonly router = inject(Router);

  protected readonly submitting = signal(false);
  protected readonly loginError = signal('');

  protected readonly form = new FormGroup({
    email: new FormControl('', { nonNullable: true, validators: Validators.required }),
    password: new FormControl('', { nonNullable: true, validators: Validators.required }),
  });

  protected showRequired(name: 'email' | 'password'): boolean {
    const control = this.form.controls[name];

    return control.touched && control.hasError('required');
  }

  protected submit(): void {
    if (this.submitting()) {
      return;
    }

    this.loginError.set('');

    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }

    this.submitting.set(true);

    this.authService.login(this.form.getRawValue()).subscribe({
      next: () => {
        this.submitting.set(false);
        this.router.navigateByUrl('/quotes');
      },
      error: (err: AppError) => {
        // The shared 401 message is about an expired token, which does not fit a failed login.
        this.loginError.set(
          err.status === 401
            ? 'Incorrect email or password.'
            : (err.userMessage ?? 'Could not log in. Please try again.'),
        );
        this.submitting.set(false);
      },
    });
  }
}
