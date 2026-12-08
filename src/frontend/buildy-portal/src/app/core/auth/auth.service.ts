/**
 * Auth Service - Aligned with docs/api/auth-flow.md & IdentityEndpoints.cs
 * - Access JWT kept in memory only (15 min lifetime)
 * - Refresh token handled exclusively via HttpOnly SameSite=Strict cookie (buildy.refresh)
 * - Permissions derived from active tenant Role via ROLE_DEFAULT_PERMISSIONS
 */

import { Injectable, computed, inject, signal } from '@angular/core';
import { HttpContext } from '@angular/common/http';
import { Router } from '@angular/router';
import { Observable, catchError, finalize, firstValueFrom, of, shareReplay, tap } from 'rxjs';
import { ApiClient } from '../http/api-client';
import { TenantService } from '../services/tenant.service';
import { environment } from '../../../environments/environment';
import {
  AuthenticationResponse,
  ForgotPasswordRequest,
  LoginRequest,
  PERMISSIONS,
  ROLE_DEFAULT_PERMISSIONS,
  RegisterRequest,
  ResetPasswordRequest,
  UpdateProfileRequest,
  UserProfileResponse
} from '../models';
import { SKIP_AUTH_REFRESH_REDIRECT } from '../interceptors/error.interceptor';

@Injectable({ providedIn: 'root' })
export class AuthService extends ApiClient {
  private readonly router = inject(Router);
  private readonly tenantService = inject(TenantService);

  private readonly _user = signal<UserProfileResponse | null>(null);
  private readonly _accessToken = signal<string | null>(null);
  private readonly _accessTokenExpiresAt = signal<string | null>(null);
  private readonly _isAuthenticated = signal(false);

  private inFlightRefresh$: Observable<AuthenticationResponse> | null = null;

  readonly user = this._user.asReadonly();
  readonly tenant = this.tenantService.currentTenant;
  readonly accessToken = this._accessToken.asReadonly();
  readonly accessTokenExpiresAt = this._accessTokenExpiresAt.asReadonly();
  readonly isAuthenticated = this._isAuthenticated.asReadonly();

  readonly permissions = computed(() => {
    const u = this._user();
    if (!u) return [] as string[];
    return [...(ROLE_DEFAULT_PERMISSIONS[u.role] ?? [])];
  });

  readonly isOwner = computed(() => this._user()?.role === 'Owner');
  readonly isAdmin = computed(() => this.hasPermission(PERMISSIONS.USERS_MANAGE));
  readonly isEditor = computed(() => this.hasPermission(PERMISSIONS.SITES_WRITE));
  readonly isViewer = computed(() => this.hasPermission(PERMISSIONS.SITES_READ));

  async initAuth(): Promise<void> {
    if (environment.useMocks) {
      const { mockUserProfile, mockTenant } = await import('../http/mock-data-core');
      this._user.set(mockUserProfile);
      this._accessToken.set('mock-jwt-access-token');
      this._accessTokenExpiresAt.set(new Date(Date.now() + 15 * 60_000).toISOString());
      this._isAuthenticated.set(true);
      this.tenantService.setCurrentTenant(mockTenant);
      return;
    }

    // Attempt silent session restore via HttpOnly buildy.refresh cookie
    try {
      await firstValueFrom(
        this.http
          .post<AuthenticationResponse>(
            `${this.baseUrl}/auth/refresh`,
            {},
            {
              withCredentials: true,
              context: new HttpContext().set(SKIP_AUTH_REFRESH_REDIRECT, true)
            }
          )
          .pipe(
            tap(res => this.setSession(res)),
            catchError(() => {
              this.clearSession();
              return of(null);
            })
          )
      );
    } catch {
      this.clearSession();
    }
  }

  getAccessToken(): string | null {
    return this._accessToken();
  }

  register(data: RegisterRequest): Observable<AuthenticationResponse> {
    return this.post<AuthenticationResponse>('/auth/register', data).pipe(
      tap(response => {
        this.setSession(response, data.tenantName);
      })
    );
  }

  login(credentials: LoginRequest): Observable<AuthenticationResponse> {
    return this.post<AuthenticationResponse>('/auth/login', credentials).pipe(
      tap(response => this.setSession(response))
    );
  }

  refreshToken(): Observable<AuthenticationResponse> {
    if (!this.inFlightRefresh$) {
      this.inFlightRefresh$ = this.http
        .post<AuthenticationResponse>(`${this.baseUrl}/auth/refresh`, {}, { withCredentials: true })
        .pipe(
          tap(response => this.setSession(response)),
          finalize(() => {
            this.inFlightRefresh$ = null;
          }),
          shareReplay(1)
        );
    }
    return this.inFlightRefresh$;
  }

  forgotPassword(payload: ForgotPasswordRequest): Observable<void> {
    return this.post<void>('/auth/forgot-password', payload);
  }

  resetPassword(payload: ResetPasswordRequest): Observable<void> {
    return this.post<void>('/auth/reset-password', payload);
  }

  loadProfile(): Observable<UserProfileResponse> {
    return this.get<UserProfileResponse>('/users/me').pipe(
      tap(profile => {
        this._user.set(profile);
        this.syncTenantFromProfile(profile);
      })
    );
  }

  updateProfile(payload: UpdateProfileRequest): Observable<UserProfileResponse> {
    return this.put<UserProfileResponse>('/users/me', payload).pipe(
      tap(updated => {
        this._user.set(updated);
      })
    );
  }

  logout(): void {
    this.post<void>('/auth/logout', {})
      .pipe(catchError(() => of(void 0)))
      .subscribe(() => {
        this.clearSession();
        this.router.navigate(['/auth/login']);
      });
  }

  hasPermission(permission: string): boolean {
    return this.permissions().includes(permission);
  }

  hasAnyPermission(permissions: string[]): boolean {
    return permissions.some(p => this.hasPermission(p));
  }

  hasAllPermissions(permissions: string[]): boolean {
    return permissions.every(p => this.hasPermission(p));
  }

  private setSession(data: AuthenticationResponse, tenantNameHint?: string): void {
    this._user.set(data.user);
    this._accessToken.set(data.accessToken);
    this._accessTokenExpiresAt.set(data.accessTokenExpiresAt);
    this._isAuthenticated.set(true);
    this.syncTenantFromProfile(data.user, tenantNameHint);
  }

  private syncTenantFromProfile(profile: UserProfileResponse, tenantNameHint?: string): void {
    const existing = this.tenantService.currentTenant();
    if (existing && existing.id === profile.tenantId) {
      return;
    }
    this.tenantService.setCurrentTenant({
      id: profile.tenantId,
      name: tenantNameHint || existing?.name || 'Mi Espacio Buildy',
      slug: (tenantNameHint || existing?.slug || 'mi-espacio')
        .toLowerCase()
        .replace(/[^a-z0-9]+/g, '-')
        .replace(/^-+|-+$/g, ''),
      plan: existing?.plan ?? { id: 'plan-free', name: 'free', displayName: 'Gratis' },
      settings: existing?.settings ?? {
        timezone: 'America/Lima',
        language: 'es',
        dateFormat: 'DD/MM/YYYY',
        currency: 'USD'
      },
      createdAt: new Date().toISOString()
    });
  }

  private clearSession(): void {
    this._user.set(null);
    this._accessToken.set(null);
    this._accessTokenExpiresAt.set(null);
    this._isAuthenticated.set(false);
  }
}
