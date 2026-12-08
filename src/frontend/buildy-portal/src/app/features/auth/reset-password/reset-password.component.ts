import { Component, OnInit, inject, input, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { ButtonModule } from 'primeng/button';
import { InputTextModule } from 'primeng/inputtext';
import { PasswordModule } from 'primeng/password';
import { MessageService } from 'primeng/api';
import { AuthService } from '../../../core/auth/auth.service';

@Component({
  selector: 'app-reset-password',
  standalone: true,
  imports: [ReactiveFormsModule, RouterLink, ButtonModule, InputTextModule, PasswordModule],
  template: `
    <div class="auth-page">
      <div class="auth-card">
        <h1>Nueva contraseña</h1>
        <p class="subtitle">Define una nueva contraseña segura (mínimo 12 caracteres).</p>

        <form [formGroup]="form" (ngSubmit)="submit()" class="auth-form">
          <div class="field">
            <label for="email">Correo electrónico</label>
            <input id="email" pInputText type="email" formControlName="email" placeholder="tu@negocio.com" />
          </div>
          <div class="field">
            <label for="token">Token de restablecimiento</label>
            <input id="token" pInputText formControlName="token" />
          </div>
          <div class="field">
            <label for="newPassword">Nueva contraseña</label>
            <p-password inputId="newPassword" formControlName="newPassword" [toggleMask]="true" styleClass="w-full" inputStyleClass="w-full" />
          </div>
          <div class="field">
            <label for="confirmPassword">Confirmar contraseña</label>
            <p-password inputId="confirmPassword" formControlName="confirmPassword" [feedback]="false" [toggleMask]="true" styleClass="w-full" inputStyleClass="w-full" />
          </div>

          <p-button
            type="submit"
            label="Restablecer contraseña"
            [loading]="submitting()"
            [disabled]="form.invalid || submitting()"
            styleClass="w-full"
          />
        </form>

        <div class="auth-footer">
          <a routerLink="/auth/login">Volver al login</a>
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
    .auth-footer { margin-top: 1.25rem; text-align: center; font-size: 0.875rem; color: #4f46e5; }
  `]
})
export class ResetPasswordComponent implements OnInit {
  private readonly fb = inject(FormBuilder);
  private readonly authService = inject(AuthService);
  private readonly router = inject(Router);
  private readonly messageService = inject(MessageService);

  readonly token = input<string>('');
  readonly email = input<string>('');
  readonly submitting = signal(false);

  readonly form = this.fb.nonNullable.group({
    email: ['', [Validators.required, Validators.email]],
    token: ['', [Validators.required]],
    newPassword: ['', [Validators.required, Validators.minLength(12)]],
    confirmPassword: ['', [Validators.required]]
  });

  ngOnInit(): void {
    this.form.patchValue({
      email: this.email() || '',
      token: this.token() || ''
    });
  }

  submit(): void {
    if (this.form.invalid) return;
    const val = this.form.getRawValue();
    if (val.newPassword !== val.confirmPassword) {
      this.messageService.add({ severity: 'error', summary: 'Contraseñas distintas', detail: 'Confirma la misma contraseña.' });
      return;
    }
    this.submitting.set(true);
    this.authService
      .resetPassword({
        email: val.email,
        token: val.token,
        newPassword: val.newPassword
      })
      .subscribe({
        next: () => {
          this.submitting.set(false);
          this.messageService.add({ severity: 'success', summary: 'Listo', detail: 'Contraseña restablecida correctamente.' });
          this.router.navigate(['/auth/login']);
        },
        error: () => this.submitting.set(false)
      });
  }
}
