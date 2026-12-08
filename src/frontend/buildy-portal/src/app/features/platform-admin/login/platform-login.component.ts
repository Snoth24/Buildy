/**
 * Platform operator login (SA-02). Separate from the tenant login: it never creates accounts,
 * never uses the tenant session, and a wrong password, an unknown user or a user without a
 * platform grant all get the same message (the API answers 401 for all of them).
 */

import { ChangeDetectionStrategy, Component, inject, input, signal } from '@angular/core';
import { HttpErrorResponse } from '@angular/common/http';
import { FormsModule } from '@angular/forms';
import { Router } from '@angular/router';
import { ButtonModule } from 'primeng/button';
import { PlatformSessionService } from '../core/platform-session.service';

@Component({
  selector: 'app-platform-login',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [FormsModule, ButtonModule],
  template: `
    <main class="wrap">
      <form class="card" (ngSubmit)="submit()" aria-labelledby="platform-login-title" autocomplete="on">
        <p class="badge">Administración de la plataforma</p>
        <h1 id="platform-login-title">Acceso de operadores</h1>
        <p class="muted">Solo para operadores de Buildy con acceso de plataforma configurado. Las cuentas de clientes entran por el portal.</p>

        @if (ended(); as e) { <p class="info" role="status" data-testid="login-ended">{{ e }}</p> }

        <label>Correo
          <input name="email" type="email" autocomplete="username" required maxlength="256" [(ngModel)]="email" data-testid="platform-email" />
        </label>
        <label>Contraseña
          <input name="password" type="password" autocomplete="current-password" required maxlength="128" [(ngModel)]="password" data-testid="platform-password" />
        </label>
        <label>Código de verificación (si tu cuenta lo usa)
          <input name="code" inputmode="numeric" autocomplete="one-time-code" maxlength="10" [(ngModel)]="code" data-testid="platform-code" />
        </label>

        @if (error(); as e) { <p class="error" role="alert" data-testid="login-error">{{ e }}</p> }

        <p-button type="submit" [label]="busy() ? 'Entrando…' : 'Entrar'" [disabled]="busy() || !email.trim() || !password" styleClass="w-full" data-testid="platform-submit" />
      </form>
    </main>
  `,
  styles: [`
    .wrap { min-height: 100vh; display: grid; place-items: center; background: #0f172a; padding: 1rem; }
    .card { width: min(400px, 100%); background: #fff; border-radius: 0.8rem; padding: 2rem; display: flex; flex-direction: column; gap: 0.75rem; }
    .badge { margin: 0; font-size: 0.7rem; text-transform: uppercase; letter-spacing: 0.08em; color: #b45309; font-weight: 700; }
    h1 { margin: 0; font-size: 1.3rem; }
    .muted { margin: 0; color: #64748b; font-size: 0.82rem; }
    label { display: flex; flex-direction: column; gap: 0.25rem; font-size: 0.8rem; color: #475569; }
    input { border: 1px solid #cbd5e1; border-radius: 0.4rem; padding: 0.5rem; font: inherit; }
    .error { margin: 0; color: #b91c1c; font-size: 0.85rem; }
    .info { margin: 0; padding: 0.5rem 0.7rem; border-radius: 0.4rem; background: #fef3c7; color: #92400e; font-size: 0.82rem; }
    :host ::ng-deep .w-full { width: 100%; }
  `]
})
export class PlatformLoginComponent {
  private readonly session = inject(PlatformSessionService);
  private readonly router = inject(Router);

  /** ?returnUrl= (router input binding); only /platform-admin paths are honoured. */
  readonly returnUrl = input<string | undefined>(undefined);

  readonly busy = signal(false);
  readonly error = signal<string | null>(null);
  readonly ended = signal<string | null>(endMessage(this.session.lastEnd()));

  email = '';
  password = '';
  code = '';

  submit(): void {
    if (this.busy() || !this.email.trim() || !this.password) return;
    this.busy.set(true);
    this.error.set(null);
    this.session.login({ email: this.email, password: this.password, twoFactorCode: this.code }).subscribe({
      next: () => {
        this.busy.set(false);
        this.password = '';
        void this.router.navigateByUrl(safeReturnUrl(this.returnUrl()));
      },
      error: (err: unknown) => {
        this.busy.set(false);
        this.password = '';
        this.error.set(loginError(err));
      }
    });
  }
}

export function safeReturnUrl(url: string | undefined): string {
  return url && /^\/platform-admin(\/|\?|$)/.test(url) && !url.startsWith('/platform-admin/login') ? url : '/platform-admin';
}

function loginError(err: unknown): string {
  if (err instanceof HttpErrorResponse) {
    if (err.status === 401 || err.status === 400) return 'Credenciales inválidas o sin acceso de plataforma.';
    if (err.status === 429) return 'Demasiados intentos. Espera un minuto e inténtalo de nuevo.';
    if (err.status === 0) return 'No se pudo conectar con el API.';
  }
  return 'No se pudo iniciar sesión. Inténtalo más tarde.';
}

function endMessage(reason: string | null): string | null {
  if (reason === 'expired') return 'Tu sesión de plataforma expiró. Vuelve a entrar.';
  if (reason === 'rejected') return 'El API rechazó tu sesión (expirada o revocada). Vuelve a entrar.';
  return null;
}
