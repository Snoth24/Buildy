/**
 * Platform operator session (SA-02 contract, Agent A).
 *
 * - Separate from the tenant session: its own login (POST /api/platform/auth/login), its own
 *   short-lived token, no refresh cookie, never mixed with the tenant token.
 * - Kept in memory only: a reload or a new tab asks for the login again, and nothing is written
 *   to localStorage/sessionStorage where a script could read it later.
 * - Ends by itself at the token expiry.
 */

import { HttpClient, HttpContext } from '@angular/common/http';
import { Injectable, OnDestroy, computed, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { Observable, tap } from 'rxjs';
import { environment } from '../../../../environments/environment';
import { SKIP_AUTH_REFRESH_REDIRECT } from '../../../core/interceptors/error.interceptor';
import { PlatformPermission, permissionsFor } from './platform-permissions';

export interface PlatformLoginRequest {
  email: string;
  password: string;
  twoFactorCode?: string;
}

export interface PlatformAuthenticationResponse {
  accessToken: string;
  accessTokenExpiresAt: string;
  userId: string;
  roles: string[];
}

interface Session {
  token: string;
  expiresAt: number;
  userId: string;
  roles: string[];
}

export type SessionEndReason = 'expired' | 'rejected' | 'logout';

@Injectable({ providedIn: 'root' })
export class PlatformSessionService implements OnDestroy {
  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);
  private readonly session = signal<Session | null>(null);
  private timer: ReturnType<typeof setTimeout> | null = null;

  /** Why the last session ended (shown once on the login page). */
  readonly lastEnd = signal<SessionEndReason | null>(null);

  readonly isAuthenticated = computed(() => this.session() !== null);
  readonly userId = computed(() => this.session()?.userId ?? null);
  readonly roles = computed(() => this.session()?.roles ?? []);
  readonly expiresAt = computed(() => this.session()?.expiresAt ?? null);
  readonly permissions = computed(() => permissionsFor(this.roles()));

  login(request: PlatformLoginRequest): Observable<PlatformAuthenticationResponse> {
    return this.http
      .post<PlatformAuthenticationResponse>(
        `${environment.apiBaseUrl}/platform/auth/login`,
        {
          email: request.email.trim(),
          password: request.password,
          twoFactorCode: request.twoFactorCode?.trim() || undefined
        },
        // A 401 here is "wrong credentials": no tenant refresh, no tenant logout, no toast.
        { context: new HttpContext().set(SKIP_AUTH_REFRESH_REDIRECT, true) }
      )
      .pipe(tap(response => this.start(response)));
  }

  /** Token for the platform routes only (see platformAuthInterceptor). */
  token(): string | null {
    const current = this.session();
    if (!current) return null;
    if (Date.now() >= current.expiresAt) {
      this.end('expired');
      return null;
    }
    return current.token;
  }

  has(permission: PlatformPermission): boolean {
    return this.permissions().has(permission);
  }

  hasAny(permissions: readonly PlatformPermission[]): boolean {
    return permissions.some(permission => this.has(permission));
  }

  /** Ends the session and returns to the platform login. */
  end(reason: SessionEndReason, returnUrl?: string): void {
    const hadSession = this.session() !== null;
    this.clear();
    this.lastEnd.set(reason);
    if (hadSession || reason !== 'logout') {
      void this.router.navigate(['/platform-admin/login'], returnUrl ? { queryParams: { returnUrl } } : undefined);
    }
  }

  ngOnDestroy(): void {
    this.clearTimer();
  }

  private start(response: PlatformAuthenticationResponse): void {
    const expiresAt = Date.parse(response.accessTokenExpiresAt);
    this.session.set({
      token: response.accessToken,
      expiresAt: Number.isFinite(expiresAt) ? expiresAt : Date.now(),
      userId: response.userId,
      roles: [...(response.roles ?? [])]
    });
    this.lastEnd.set(null);
    this.clearTimer();
    const remaining = this.session()!.expiresAt - Date.now();
    this.timer = setTimeout(() => this.end('expired', this.router.url), Math.max(0, Math.min(remaining, 2_147_000_000)));
  }

  private clear(): void {
    this.clearTimer();
    this.session.set(null);
  }

  private clearTimer(): void {
    if (this.timer) clearTimeout(this.timer);
    this.timer = null;
  }
}
