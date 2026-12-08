import { HttpClient, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Router, UrlTree, provideRouter } from '@angular/router';
import { AuthService } from '../../../core/auth/auth.service';
import { authInterceptor } from '../../../core/interceptors/auth.interceptor';
import { SKIP_AUTH_REFRESH_REDIRECT } from '../../../core/interceptors/error.interceptor';
import { platformAuthInterceptor } from './platform-auth.interceptor';
import { PLATFORM_PERMISSIONS as P, PLATFORM_ROLES, permissionsFor } from './platform-permissions';
import { PlatformSessionService } from './platform-session.service';
import { firstSection, platformSectionGuard, platformSessionGuard } from './platform.guards';

describe('platform roles (SA-01 mirror)', () => {
  it('grants each role only its matrix permissions', () => {
    const superAdmin = permissionsFor([PLATFORM_ROLES.superAdmin]);
    expect(superAdmin.size).toBe(Object.keys(P).length);

    const support = permissionsFor(['PLATFORM.SUPPORT']); // case-insensitive like the API
    expect(support.has(P.usersSupport)).toBe(true);
    expect(support.has(P.billingRead)).toBe(false);
    expect(support.has(P.tenantsStatusWrite)).toBe(false);
    expect(support.has(P.auditRead)).toBe(false);

    const billing = permissionsFor([PLATFORM_ROLES.billing]);
    expect(billing.has(P.billingPaymentsConfirm)).toBe(true);
    expect(billing.has(P.usersRead)).toBe(false);

    // Tenant roles and unknown values grant nothing.
    expect(permissionsFor(['Owner', 'Admin', 'platform.unknown']).size).toBe(0);
  });
});

describe('PlatformSessionService and platformAuthInterceptor (SA-09)', () => {
  let http: HttpTestingController;
  let session: PlatformSessionService;
  let client: HttpClient;
  const tenantToken = 'tenant-token';

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        provideHttpClient(withInterceptors([platformAuthInterceptor, authInterceptor])),
        provideHttpClientTesting(),
        { provide: AuthService, useValue: { getAccessToken: () => tenantToken } }
      ]
    });
    http = TestBed.inject(HttpTestingController);
    session = TestBed.inject(PlatformSessionService);
    client = TestBed.inject(HttpClient);
  });

  afterEach(() => {
    http.verify();
    vi.useRealTimers();
  });

  function login(roles: string[], expiresInMs = 15 * 60_000) {
    session.login({ email: ' op@buildy.app ', password: 'secret', twoFactorCode: '' }).subscribe();
    const req = http.expectOne(r => r.url.endsWith('/platform/auth/login'));
    expect(req.request.headers.has('Authorization')).toBe(false); // never the tenant token
    expect(req.request.body).toEqual({ email: 'op@buildy.app', password: 'secret', twoFactorCode: undefined });
    expect(req.request.context.get(SKIP_AUTH_REFRESH_REDIRECT)).toBe(true);
    req.flush({ accessToken: 'platform-token', accessTokenExpiresAt: new Date(Date.now() + expiresInMs).toISOString(), userId: 'u1', roles });
  }

  it('sends the platform token only to platform routes and the tenant token only to tenant routes', () => {
    login([PLATFORM_ROLES.support]);
    expect(session.has(P.usersRead)).toBe(true);
    expect(session.has(P.billingRead)).toBe(false);

    client.get('http://localhost:5000/api/platform/tenants').subscribe();
    client.get('/api/platform-admin/usage/overview').subscribe();
    client.get('/api/sites/websites').subscribe();

    const platform = http.expectOne(r => r.url.endsWith('/api/platform/tenants'));
    expect(platform.request.headers.get('Authorization')).toBe('Bearer platform-token');
    expect(platform.request.context.get(SKIP_AUTH_REFRESH_REDIRECT)).toBe(true);
    expect(http.expectOne('/api/platform-admin/usage/overview').request.headers.get('Authorization')).toBe('Bearer platform-token');
    expect(http.expectOne('/api/sites/websites').request.headers.get('Authorization')).toBe(`Bearer ${tenantToken}`);
    http.match(() => true).forEach(r => r.flush({}));
  });

  it('never sends the tenant token to a platform route without a platform session', () => {
    client.get('/api/platform/users').subscribe({ error: () => undefined });
    const req = http.expectOne('/api/platform/users');
    expect(req.request.headers.has('Authorization')).toBe(false);
    req.flush(null, { status: 401, statusText: 'Unauthorized' });
  });

  it('ends the session on a 401 from a platform route and at the token expiry', () => {
    const router = TestBed.inject(Router);
    const navigate = vi.spyOn(router, 'navigate').mockResolvedValue(true);
    login([PLATFORM_ROLES.superAdmin]);

    client.get('/api/platform/audit').subscribe({ error: () => undefined });
    http.expectOne('/api/platform/audit').flush(null, { status: 401, statusText: 'Unauthorized' });
    expect(session.isAuthenticated()).toBe(false);
    expect(session.lastEnd()).toBe('rejected');
    expect(navigate).toHaveBeenCalledWith(['/platform-admin/login'], expect.anything());

    vi.useFakeTimers();
    login([PLATFORM_ROLES.superAdmin], 1000);
    expect(session.token()).toBe('platform-token');
    vi.advanceTimersByTime(1001);
    expect(session.isAuthenticated()).toBe(false);
    expect(session.lastEnd()).toBe('expired');
  });

  it('guards: no session goes to the platform login; a section outside the roles goes to the first allowed one', () => {
    const router = TestBed.inject(Router);
    const state = { url: '/platform-admin/tenants' } as never;
    const noSession = TestBed.runInInjectionContext(() => platformSessionGuard({} as never, state)) as UrlTree;
    expect(router.serializeUrl(noSession)).toBe('/platform-admin/login?returnUrl=%2Fplatform-admin%2Ftenants');

    login([PLATFORM_ROLES.billing]);
    expect(TestBed.runInInjectionContext(() => platformSessionGuard({} as never, state))).toBe(true);
    const users = TestBed.runInInjectionContext(() => platformSectionGuard([P.usersRead])({} as never, state)) as UrlTree;
    expect(router.serializeUrl(users)).toBe('/platform-admin/usage');
    expect(TestBed.runInInjectionContext(() => platformSectionGuard([P.billingRead])({} as never, state))).toBe(true);
    expect(firstSection(session)).toBe('usage');
  });
});
