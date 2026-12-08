import { HttpErrorResponse } from '@angular/common/http';
import { Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { ButtonModule } from 'primeng/button';
import { InputTextModule } from 'primeng/inputtext';
import { PasswordModule } from 'primeng/password';
import { MessageService } from 'primeng/api';
import { AuthService } from '../../../core/auth/auth.service';

@Component({
  selector: 'app-login',
  standalone: true,
  imports: [ReactiveFormsModule, RouterLink, ButtonModule, InputTextModule, PasswordModule],
  template: `
    <div class="auth-page">
      <div class="auth-card">
        <div class="auth-header">
          <div class="logo-pill">Buildy</div>
          <h1>Bienvenido de nuevo</h1>
          <p>Ingresa a tu cuenta para administrar tus sitios web</p>
        </div>

        <form [formGroup]="form" (ngSubmit)="submit()" class="auth-form">
          <div class="field">
            <label for="email">Correo electrónico</label>
            <input id="email" pInputText type="email" formControlName="email" placeholder="tu@negocio.com" class="w-full" />
          </div>

          <div class="field">
            <label for="password">Contraseña</label>
            <p-password
              inputId="password"
              formControlName="password"
              [feedback]="false"
              [toggleMask]="true"
              styleClass="w-full"
              inputStyleClass="w-full"
            />
          </div>

          <div class="auth-links-row">
            <a routerLink="/auth/forgot-password">¿Olvidaste tu contraseña?</a>
          </div>

          @if (suspended()) {
            <p class="auth-suspended" role="alert" data-testid="login-suspended">Cuenta suspendida, contacta a soporte.</p>
          }

          <p-button
            type="submit"
            label="Iniciar sesión"
            icon="pi pi-sign-in"
            [loading]="submitting()"
            [disabled]="form.invalid || submitting()"
            styleClass="w-full"
          />
        </form>

        <div class="auth-footer">
          ¿Aún no tienes cuenta?
          <a routerLink="/auth/register">Crea tu sitio en 5 minutos</a>
        </div>
      </div>
    </div>
  `,
  styles: [`
    .auth-page {
      min-height: 100vh;
      display: grid;
      place-items: center;
      padding: 1.5rem;
      background: linear-gradient(135deg, #eef2ff 0%, #f8fafc 60%, #ecfeff 100%);
    }
    .auth-card {
      width: 100%;
      max-width: 430px;
      background: #fff;
      border: 1px solid #e2e8f0;
      border-radius: 1rem;
      padding: 2rem;
      box-shadow: 0 12px 32px rgba(15, 23, 42, 0.08);
    }
    .auth-header {
      text-align: center;
      margin-bottom: 1.5rem;
    }
    .logo-pill {
      display: inline-block;
      padding: 0.3rem 0.85rem;
      border-radius: 999px;
      background: #4f46e5;
      color: #fff;
      font-weight: 700;
      font-size: 0.85rem;
      margin-bottom: 0.75rem;
    }
    .auth-header h1 {
      margin: 0;
      font-size: 1.45rem;
    }
    .auth-header p {
      margin: 0.35rem 0 0;
      color: #64748b;
      font-size: 0.9rem;
    }
    .auth-form {
      display: flex;
      flex-direction: column;
      gap: 1rem;
    }
    .field {
      display: flex;
      flex-direction: column;
      gap: 0.4rem;
    }
    .field label {
      font-size: 0.875rem;
      font-weight: 600;
    }
    .w-full {
      width: 100%;
    }
    .auth-links-row {
      text-align: right;
      font-size: 0.85rem;
      color: #4f46e5;
    }
    .auth-footer {
      margin-top: 1.5rem;
      text-align: center;
      font-size: 0.875rem;
      color: #64748b;
    }
    .auth-suspended {
      margin: 0;
      padding: 0.6rem 0.8rem;
      border-radius: 0.5rem;
      background: #fef2f2;
      color: #991b1b;
      font-size: 0.875rem;
    }
    .auth-footer a {
      color: #4f46e5;
      font-weight: 600;
      margin-left: 0.25rem;
    }
  `]
})
export class LoginComponent {
  private readonly fb = inject(FormBuilder);
  private readonly authService = inject(AuthService);
  private readonly router = inject(Router);
  private readonly messageService = inject(MessageService);

  readonly submitting = signal(false);
  /** 403 identity.tenant_suspended: right password, but the tenant was suspended by the platform. */
  readonly suspended = signal(false);
  readonly form = this.fb.nonNullable.group({
    email: ['demo@buildy.app', [Validators.required, Validators.email]],
    password: ['BuildyDemo123!', [Validators.required, Validators.minLength(6)]]
  });

  submit(): void {
    if (this.form.invalid) return;
    this.submitting.set(true);
    this.suspended.set(false);
    this.authService.login(this.form.getRawValue()).subscribe({
      next: () => {
        this.submitting.set(false);
        this.messageService.add({ severity: 'success', summary: 'Sesión iniciada', detail: 'Bienvenido a Buildy Sites' });
        this.router.navigate(['/dashboard']);
      },
      error: (err: unknown) => {
        this.submitting.set(false);
        this.suspended.set(isTenantSuspended(err));
      }
    });
  }
}

/** The API answers 403 identity.tenant_suspended only after a correct password. */
export function isTenantSuspended(err: unknown): boolean {
  return err instanceof HttpErrorResponse && err.status === 403 && (err.error as { title?: unknown } | null)?.title === 'identity.tenant_suspended';
}
