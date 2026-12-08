import { Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { ButtonModule } from 'primeng/button';
import { InputTextModule } from 'primeng/inputtext';
import { MessageModule } from 'primeng/message';
import { AuthService } from '../../../core/auth/auth.service';

@Component({
  selector: 'app-forgot-password',
  standalone: true,
  imports: [ReactiveFormsModule, RouterLink, ButtonModule, InputTextModule, MessageModule],
  template: `
    <div class="auth-page">
      <div class="auth-card">
        <h1>Recuperar contraseña</h1>
        <p class="subtitle">Ingresa tu correo y te enviaremos un enlace de restablecimiento.</p>

        @if (sentMessage()) {
          <p-message severity="success" styleClass="w-full mb-3">{{ sentMessage() }}</p-message>
        }

        <form [formGroup]="form" (ngSubmit)="submit()" class="auth-form">
          <div class="field">
            <label for="email">Correo electrónico</label>
            <input id="email" pInputText type="email" formControlName="email" placeholder="tu@negocio.com" />
          </div>
          <p-button
            type="submit"
            label="Enviar instrucciones"
            [loading]="submitting()"
            [disabled]="form.invalid || submitting()"
            styleClass="w-full"
          />
        </form>

        <div class="auth-footer">
          <a routerLink="/auth/login">Volver al inicio de sesión</a>
        </div>
      </div>
    </div>
  `,
  styles: [`
    .auth-page { min-height: 100vh; display: grid; place-items: center; padding: 1.5rem; background: #f8fafc; }
    .auth-card { width: 100%; max-width: 420px; background: #fff; border: 1px solid #e2e8f0; border-radius: 1rem; padding: 2rem; }
    h1 { margin: 0 0 0.35rem; font-size: 1.4rem; }
    .subtitle { margin: 0 0 1.25rem; color: #64748b; font-size: 0.9rem; }
    .auth-form { display: flex; flex-direction: column; gap: 1rem; }
    .field { display: flex; flex-direction: column; gap: 0.35rem; }
    .field label { font-size: 0.875rem; font-weight: 600; }
    .w-full { width: 100%; }
    .mb-3 { margin-bottom: 1rem; display: block; }
    .auth-footer { margin-top: 1.25rem; text-align: center; font-size: 0.875rem; color: #4f46e5; }
  `]
})
export class ForgotPasswordComponent {
  private readonly fb = inject(FormBuilder);
  private readonly authService = inject(AuthService);

  readonly submitting = signal(false);
  readonly sentMessage = signal<string | null>(null);
  readonly form = this.fb.nonNullable.group({
    email: ['', [Validators.required, Validators.email]]
  });

  submit(): void {
    if (this.form.invalid) return;
    this.submitting.set(true);
    this.authService.forgotPassword(this.form.getRawValue()).subscribe({
      next: () => {
        this.submitting.set(false);
        this.sentMessage.set(
          'Si el correo está registrado, enviamos un enlace para restablecer tu contraseña.'
        );
      },
      error: () => this.submitting.set(false)
    });
  }
}
