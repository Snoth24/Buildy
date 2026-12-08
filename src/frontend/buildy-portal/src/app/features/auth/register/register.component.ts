import { Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { ButtonModule } from 'primeng/button';
import { InputTextModule } from 'primeng/inputtext';
import { PasswordModule } from 'primeng/password';
import { CheckboxModule } from 'primeng/checkbox';
import { MessageService } from 'primeng/api';
import { AuthService } from '../../../core/auth/auth.service';

@Component({
  selector: 'app-register',
  standalone: true,
  imports: [ReactiveFormsModule, RouterLink, ButtonModule, InputTextModule, PasswordModule, CheckboxModule],
  template: `
    <div class="auth-page">
      <div class="auth-card">
        <div class="auth-header">
          <div class="logo-pill">Buildy Sites</div>
          <h1>Crea tu cuenta gratis</h1>
          <p>Lanza tu sitio web profesional en menos de 5 minutos</p>
        </div>

        <form [formGroup]="form" (ngSubmit)="submit()" class="auth-form">
          <div class="field">
            <label for="displayName">Tu nombre completo</label>
            <input id="displayName" pInputText formControlName="displayName" placeholder="Ana López" />
          </div>

          <div class="field">
            <label for="tenantName">Nombre de tu negocio</label>
            <input id="tenantName" pInputText formControlName="tenantName" placeholder="Ej. Veterinaria Huellitas" />
          </div>

          <div class="field">
            <label for="email">Correo electrónico</label>
            <input id="email" pInputText type="email" formControlName="email" placeholder="ana@minegocio.com" />
          </div>

          <div class="field">
            <label for="password">Contraseña (mínimo 12 caracteres)</label>
            <p-password inputId="password" formControlName="password" [toggleMask]="true" styleClass="w-full" inputStyleClass="w-full" />
          </div>

          <div class="field">
            <label for="confirmPassword">Confirmar contraseña</label>
            <p-password inputId="confirmPassword" formControlName="confirmPassword" [feedback]="false" [toggleMask]="true" styleClass="w-full" inputStyleClass="w-full" />
          </div>

          <label class="terms-row">
            <p-checkbox formControlName="acceptTerms" [binary]="true" />
            <span>Acepto los términos de servicio y política de privacidad</span>
          </label>

          <p-button
            type="submit"
            data-testid="register-submit"
            label="Registrarme y continuar"
            icon="pi pi-arrow-right"
            [loading]="submitting()"
            [disabled]="form.invalid || submitting()"
            styleClass="w-full"
          />
        </form>

        <div class="auth-footer">
          ¿Ya tienes cuenta?
          <a routerLink="/auth/login">Inicia sesión</a>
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
      max-width: 480px;
      background: #fff;
      border: 1px solid #e2e8f0;
      border-radius: 1rem;
      padding: 2rem;
      box-shadow: 0 12px 32px rgba(15, 23, 42, 0.08);
    }
    .auth-header { text-align: center; margin-bottom: 1.25rem; }
    .logo-pill {
      display: inline-block;
      padding: 0.3rem 0.85rem;
      border-radius: 999px;
      background: #4f46e5;
      color: #fff;
      font-weight: 700;
      font-size: 0.85rem;
      margin-bottom: 0.6rem;
    }
    .auth-header h1 { margin: 0; font-size: 1.4rem; }
    .auth-header p { margin: 0.35rem 0 0; color: #64748b; font-size: 0.9rem; }
    .auth-form { display: flex; flex-direction: column; gap: 0.9rem; }
    .field { display: flex; flex-direction: column; gap: 0.35rem; }
    .field label { font-size: 0.85rem; font-weight: 600; }
    .terms-row { display: flex; align-items: center; gap: 0.5rem; font-size: 0.85rem; color: #475569; cursor: pointer; }
    .w-full { width: 100%; }
    .auth-footer { margin-top: 1.25rem; text-align: center; font-size: 0.875rem; color: #64748b; }
    .auth-footer a { color: #4f46e5; font-weight: 600; margin-left: 0.25rem; }
  `]
})
export class RegisterComponent {
  private readonly fb = inject(FormBuilder);
  private readonly authService = inject(AuthService);
  private readonly router = inject(Router);
  private readonly messageService = inject(MessageService);

  readonly submitting = signal(false);
  readonly form = this.fb.nonNullable.group({
    displayName: ['', [Validators.required]],
    tenantName: ['', [Validators.required]],
    email: ['', [Validators.required, Validators.email]],
    password: ['', [Validators.required, Validators.minLength(12)]],
    confirmPassword: ['', [Validators.required]],
    acceptTerms: [false, [Validators.requiredTrue]]
  });

  submit(): void {
    if (this.form.invalid) return;
    const raw = this.form.getRawValue();
    if (raw.password !== raw.confirmPassword) {
      this.messageService.add({ severity: 'error', summary: 'Contraseñas distintas', detail: 'Confirma la misma contraseña.' });
      return;
    }

    this.submitting.set(true);
    this.authService
      .register({
        tenantName: raw.tenantName,
        displayName: raw.displayName,
        email: raw.email,
        password: raw.password
      })
      .subscribe({
        next: () => {
          this.submitting.set(false);
          this.messageService.add({
            severity: 'success',
            summary: '¡Cuenta creada!',
            detail: 'Elige tu plan y una plantilla para iniciar.'
          });
          this.router.navigate(['/sites/create'], { queryParams: { onboarding: '1' } });
        },
        error: () => {
          this.submitting.set(false);
        }
      });
  }
}
