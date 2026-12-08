import { TestBed } from '@angular/core/testing';
import { HttpClient, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { provideRouter } from '@angular/router';
import { MessageService } from 'primeng/api';
import { AuthService } from '../auth/auth.service';
import { isAuthCookieRequest } from '../auth/auth-cookie';
import { authInterceptor } from './auth.interceptor';

describe('isAuthCookieRequest', () => {
  it('matches only /api/auth routes', () => {
    expect(isAuthCookieRequest('http://localhost:5000/api/auth/login')).toBe(true);
    expect(isAuthCookieRequest('/api/auth/refresh')).toBe(true);
    expect(isAuthCookieRequest('/api/auth/logout?x=1')).toBe(true);
    expect(isAuthCookieRequest('/api/sites/websites')).toBe(false);
    expect(isAuthCookieRequest('/api/users/me')).toBe(false);
    expect(isAuthCookieRequest('/api/sites/public/leads')).toBe(false);
    expect(isAuthCookieRequest('/api/sites/websites?next=/api/auth/login')).toBe(false);
    expect(isAuthCookieRequest('/api/authors')).toBe(false);
  });
});

describe('authInterceptor credentials', () => {
  let http: HttpClient;
  let httpMock: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        MessageService,
        provideHttpClient(withInterceptors([authInterceptor])),
        provideHttpClientTesting()
      ]
    });
    http = TestBed.inject(HttpClient);
    httpMock = TestBed.inject(HttpTestingController);
    vi.spyOn(TestBed.inject(AuthService), 'getAccessToken').mockReturnValue('jwt-access-1');
  });

  afterEach(() => httpMock.verify());

  it('sends the Bearer header but no cookies to the rest of the API', () => {
    http.get('/api/sites/websites', { withCredentials: true }).subscribe();
    const req = httpMock.expectOne('/api/sites/websites');
    expect(req.request.withCredentials).toBe(false);
    expect(req.request.headers.get('Authorization')).toBe('Bearer jwt-access-1');
    req.flush([]);
  });

  it('sends cookies to /api/auth, where the refresh cookie lives', () => {
    http.post('/api/auth/refresh', {}).subscribe();
    const req = httpMock.expectOne('/api/auth/refresh');
    expect(req.request.withCredentials).toBe(true);
    expect(req.request.headers.has('Authorization')).toBe(false);
    req.flush({});
  });

  it('does not send cookies to anonymous public endpoints', () => {
    http.post('/api/sites/public/leads', {}).subscribe();
    const req = httpMock.expectOne('/api/sites/public/leads');
    expect(req.request.withCredentials).toBe(false);
    req.flush({});
  });
});
