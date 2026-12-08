import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { SKIP_AUTH_REFRESH_REDIRECT } from '../../../core/interceptors/error.interceptor';
import { PlatformUsageApiService } from './platform-usage-api.service';

describe('PlatformUsageApiService (SA-07)', () => {
  let api: PlatformUsageApiService;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    api = TestBed.inject(PlatformUsageApiService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('reads a directory total asking for a single row, without the error toast', () => {
    let total: number | null | undefined;
    api.countTenants().subscribe(value => (total = value));

    const req = http.expectOne(r => r.url.endsWith('/platform/tenants'));
    expect(req.request.params.get('pageSize')).toBe('1');
    expect(req.request.context.get(SKIP_AUTH_REFRESH_REDIRECT)).toBe(true);
    req.flush({ items: [], page: 1, pageSize: 1, totalItems: 7 });
    expect(total).toBe(7);
  });

  it('returns null when a directory is not available or not allowed', () => {
    const results: (number | null)[] = [];
    api.countTenants().subscribe(value => results.push(value));
    api.countUsers().subscribe(value => results.push(value));

    http.expectOne(r => r.url.endsWith('/platform/tenants')).flush(null, { status: 404, statusText: 'Not Found' });
    http.expectOne(r => r.url.endsWith('/platform/users')).flush(null, { status: 403, statusText: 'Forbidden' });
    expect(results).toEqual([null, null]);
  });

  it('sends only the filters that are set', () => {
    api.searchTenants({ minState: 'Near', planCode: '', page: 1, pageSize: 25 }).subscribe();
    const req = http.expectOne(r => r.url.endsWith('/platform-admin/usage/tenants'));
    expect(req.request.params.keys().sort()).toEqual(['minState', 'page', 'pageSize']);
    req.flush({ items: [], page: 1, pageSize: 25, total: 0 });
  });
});
