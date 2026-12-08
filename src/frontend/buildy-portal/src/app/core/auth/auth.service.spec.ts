import { TestBed } from '@angular/core/testing';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { provideRouter, Router } from '@angular/router';
import { MessageService } from 'primeng/api';
import { AuthService } from './auth.service';
import { authInterceptor, csrfInterceptor, errorInterceptor } from '../interceptors';
import { AuthenticationResponse, PERMISSIONS } from '../models';
import { environment } from '../../../environments/environment';

describe('AuthService & Auth Interceptors (docs/api/auth-flow.md)', () => {
  let service: AuthService;
  let httpMock: HttpTestingController;
  let router: Router;

  const sampleAuthResponse: AuthenticationResponse = {
    accessToken: 'jwt-access-1',
    accessTokenExpiresAt: '2026-12-05T21:00:00Z',
    user: {
      id: 'u-1',
      displayName: 'Ana López',
      email: 'ana@vet.com',
      tenantId: 't-1',
      role: 'Editor'
    }
  };

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        MessageService,
        provideHttpClient(withInterceptors([authInterceptor, csrfInterceptor, errorInterceptor])),
        provideHttpClientTesting()
      ]
    });

    service = TestBed.inject(AuthService);
    httpMock = TestBed.inject(HttpTestingController);
    router = TestBed.inject(Router);
    vi.spyOn(router, 'navigate').mockResolvedValue(true);
  });

  afterEach(() => {
    httpMock.verify();
  });

  it('registers user, stores access token in memory only, and derives role permissions', () => {
    service
      .register({
        tenantName: 'Vet Huellitas',
        displayName: 'Ana López',
        email: 'ana@vet.com',
        password: 'SuperSecurePassword123!'
      })
      .subscribe();

    const req = httpMock.expectOne(`${environment.apiBaseUrl}/auth/register`);
    expect(req.request.method).toBe('POST');
    expect(req.request.withCredentials).toBe(true);
    req.flush(sampleAuthResponse, { status: 201, statusText: 'Created' });

    expect(service.isAuthenticated()).toBe(true);
    expect(service.getAccessToken()).toBe('jwt-access-1');
    expect(service.hasPermission(PERMISSIONS.SITES_WRITE)).toBe(true);
    expect(service.hasPermission(PERMISSIONS.BILLING_MANAGE)).toBe(false);
  });

  it('updates displayName via PUT /api/users/me with Bearer header', () => {
    service
      .login({ email: 'ana@vet.com', password: 'SuperSecurePassword123!' })
      .subscribe();
    httpMock.expectOne(`${environment.apiBaseUrl}/auth/login`).flush(sampleAuthResponse);

    service.updateProfile({ displayName: 'Dra. Ana López' }).subscribe();

    const req = httpMock.expectOne(`${environment.apiBaseUrl}/users/me`);
    expect(req.request.method).toBe('PUT');
    expect(req.request.headers.get('Authorization')).toBe('Bearer jwt-access-1');
    expect(req.request.body).toEqual({ displayName: 'Dra. Ana López' });
    req.flush({ ...sampleAuthResponse.user, displayName: 'Dra. Ana López' });

    expect(service.user()?.displayName).toBe('Dra. Ana López');
  });

  it('refreshes via HttpOnly cookie on 401 and retries original request', () => {
    service
      .login({ email: 'ana@vet.com', password: 'SuperSecurePassword123!' })
      .subscribe();
    httpMock.expectOne(`${environment.apiBaseUrl}/auth/login`).flush(sampleAuthResponse);

    let profileResult = '';
    service.loadProfile().subscribe(p => (profileResult = p.displayName));

    const firstAttempt = httpMock.expectOne(`${environment.apiBaseUrl}/users/me`);
    firstAttempt.flush({}, { status: 401, statusText: 'Unauthorized' });

    const refreshReq = httpMock.expectOne(`${environment.apiBaseUrl}/auth/refresh`);
    expect(refreshReq.request.method).toBe('POST');
    expect(refreshReq.request.withCredentials).toBe(true);
    expect(refreshReq.request.body).toEqual({});
    refreshReq.flush({ ...sampleAuthResponse, accessToken: 'jwt-access-2' });

    const retried = httpMock.expectOne(`${environment.apiBaseUrl}/users/me`);
    expect(retried.request.headers.get('Authorization')).toBe('Bearer jwt-access-2');
    retried.flush(sampleAuthResponse.user);

    expect(profileResult).toBe('Ana López');
    expect(service.getAccessToken()).toBe('jwt-access-2');
  });

  it('calls POST /api/auth/logout and clears session', () => {
    service
      .login({ email: 'ana@vet.com', password: 'SuperSecurePassword123!' })
      .subscribe();
    httpMock.expectOne(`${environment.apiBaseUrl}/auth/login`).flush(sampleAuthResponse);

    service.logout();
    const logoutReq = httpMock.expectOne(`${environment.apiBaseUrl}/auth/logout`);
    expect(logoutReq.request.method).toBe('POST');
    expect(logoutReq.request.withCredentials).toBe(true);
    logoutReq.flush(null, { status: 204, statusText: 'No Content' });

    expect(service.isAuthenticated()).toBe(false);
    expect(service.getAccessToken()).toBeNull();
  });
});
