import { HttpErrorResponse } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { provideNoopAnimations } from '@angular/platform-browser/animations';
import { provideRouter } from '@angular/router';
import { Observable, of, throwError } from 'rxjs';
import { PLATFORM_ROLES } from '../core/platform-permissions';
import { PlatformSessionService } from '../core/platform-session.service';
import { fakePlatformSession } from '../core/testing/fake-platform-session';
import { PlatformUsageApiService } from './platform-usage-api.service';
import { PlatformUsageComponent } from './platform-usage.component';
import { PlatformUsageOverview, TenantUsageFilters, TenantUsageRow, UsagePage, barWidth, quotaText } from './platform-usage.models';

const TENANT = '22222222-2222-4222-8222-222222222222';

const OVERVIEW: PlatformUsageOverview = {
  generatedAtUtc: '2026-12-07T10:00:00Z',
  monthStartUtc: '2026-12-01T00:00:00Z',
  tenantsWithSubscription: 4,
  tenantsByPlan: [
    { planCode: 'free', planName: 'Free', tenants: 3 },
    { planCode: 'pro', planName: 'Pro', tenants: 1 }
  ],
  subscriptionsByStatus: [{ status: 'Active', subscriptions: 4 }],
  pendingPayments: 2,
  totals: [{ limit: 'Websites', total: 9, monthly: false }, { limit: 'AiGenerationsPerMonth', total: 31, monthly: true }],
  tenantsWithUsage: 5,
  tenantsNearLimit: 1,
  tenantsAtLimit: 2,
  tenantsOverLimit: 1
};

const ROW: TenantUsageRow = {
  tenantId: TENANT,
  planCode: 'free',
  worstState: 'Over',
  worstPercent: 300,
  quotas: [
    { limit: 'Websites', used: 3, max: 1, percent: 300, state: 'Over' },
    { limit: 'AiGenerationsPerMonth', used: 2, max: null, percent: 0, state: 'Ok' }
  ]
};

class FakeApi {
  overview: Observable<PlatformUsageOverview> = of(OVERVIEW);
  tenantCount: Observable<number | null> = of(null);
  userCount: Observable<number | null> = of(null);
  tenantsResult: Observable<UsagePage<TenantUsageRow>> = of({ items: [ROW], page: 1, pageSize: 25, total: 1 });
  lastFilters: TenantUsageFilters | null = null;

  getOverview() { return this.overview; }
  countTenants() { return this.tenantCount; }
  countUsers() { return this.userCount; }
  searchTenants(filters: TenantUsageFilters) {
    this.lastFilters = filters;
    return this.tenantsResult;
  }
}

describe('PlatformUsageComponent (SA-07)', () => {
  let api: FakeApi;
  let session: ReturnType<typeof fakePlatformSession>;

  beforeEach(async () => {
    api = new FakeApi();
    session = fakePlatformSession();
    await TestBed.configureTestingModule({
      imports: [PlatformUsageComponent],
      providers: [
        provideNoopAnimations(),
        provideRouter([]),
        { provide: PlatformUsageApiService, useValue: api },
        { provide: PlatformSessionService, useValue: session }
      ]
    }).compileComponents();
  });

  it('does not ask a directory the operator cannot read, and hides links it cannot open (SA-09)', () => {
    session.roles.set([PLATFORM_ROLES.billing]); // tenants.read and billing, no users.read
    let userCalls = 0;
    api.tenantCount = of(12);
    api.userCount = new Observable<number | null>(subscriber => { userCalls++; subscriber.next(40); });
    const { el } = render();

    expect(userCalls).toBe(0);
    expect(text(el, 'kpi-users')).toContain('Dato no disponible');
    expect(text(el, 'kpi-tenants')).toContain('12');

    session.roles.set([PLATFORM_ROLES.support]); // no billing.read
    const other = TestBed.createComponent(PlatformUsageComponent);
    other.detectChanges();
    const links = [...(other.nativeElement as HTMLElement).querySelectorAll('a')].map(a => a.getAttribute('href') ?? '');
    expect(links.some(href => href.startsWith('/platform-admin/billing'))).toBe(false);
    expect(links).toContain(`/platform-admin/tenants?tenant=${TENANT}`);
  });

  it('opens a single tenant from ?tenant=, whatever its state', () => {
    const fixture = TestBed.createComponent(PlatformUsageComponent);
    fixture.componentRef.setInput('tenant', TENANT);
    fixture.detectChanges();
    expect(api.lastFilters).toEqual(expect.objectContaining({ tenantId: TENANT, minState: undefined }));
  });

  function render() {
    const fixture = TestBed.createComponent(PlatformUsageComponent);
    fixture.detectChanges();
    return { fixture, el: fixture.nativeElement as HTMLElement, cmp: fixture.componentInstance };
  }

  const text = (el: HTMLElement, id: string) => el.querySelector(`[data-testid="${id}"]`)?.textContent ?? '';

  it('shows the KPIs from Billing and says "Dato no disponible" for sources it does not have', () => {
    const { el } = render();

    expect(text(el, 'kpi-subscriptions')).toContain('4');
    expect(text(el, 'kpi-pending')).toContain('2');
    expect(text(el, 'kpi-alerts')).toContain('4'); // 1 near + 2 at + 1 over
    expect(text(el, 'kpi-tenants')).toContain('Dato no disponible');
    expect(text(el, 'kpi-users')).toContain('Dato no disponible');
    expect(text(el, 'plans')).toContain('Pro');
    expect(text(el, 'totals')).toContain('31');
    expect(el.textContent).not.toMatch(/ingresos\s+\$|revenue/i);
  });

  it('uses the tenant and user directory totals when they are available', () => {
    api.tenantCount = of(12);
    api.userCount = of(40);
    const { el } = render();
    expect(text(el, 'kpi-tenants')).toContain('12');
    expect(text(el, 'kpi-users')).toContain('40');
    expect(el.textContent).not.toContain('Dato no disponible');
  });

  it('opens on quota alerts and lists each quota with its bar, state and billing link', () => {
    const { el } = render();

    expect(api.lastFilters?.minState).toBe('Near');
    const row = el.querySelector(`[data-testid="tenant-${TENANT}"]`)!;
    expect(row.textContent).toContain('Excedido');
    expect(row.textContent).toContain('3 / 1');
    expect(row.textContent).toContain('2 / sin límite');
    const hrefs = [...row.querySelectorAll('a')].map(a => a.getAttribute('href'));
    expect(hrefs).toEqual([`/platform-admin/tenants?tenant=${TENANT}`, `/platform-admin/billing?tenant=${TENANT}`]);

    expect(barWidth(ROW.quotas[0])).toBe(100); // exceeded fills the bar
    expect(barWidth({ limit: 'Websites', used: 4, max: 5, percent: 80, state: 'Near' })).toBe(80);
    expect(quotaText(ROW.quotas[1])).toBe('2 / sin límite');
  });

  it('sends the filters to the API and rejects a tenant that is not a GUID', () => {
    const { cmp } = render();
    cmp.minState = 'Over';
    cmp.planCode = 'pro';
    cmp.limit = 'PagesPerWebsite';
    cmp.loadTenants(2);
    expect(api.lastFilters).toEqual({ tenantId: undefined, planCode: 'pro', minState: 'Over', limit: 'PagesPerWebsite', page: 2, pageSize: 25 });

    api.lastFilters = null;
    cmp.tenantId = 'acme';
    cmp.loadTenants(1);
    expect(api.lastFilters).toBeNull();
    expect(cmp.loadError()).toContain('GUID');
  });

  it('shows a safe message when the API refuses, without server details', () => {
    api.overview = throwError(() => new HttpErrorResponse({ status: 403, error: { title: 'x', detail: 'secret detail' } }));
    api.tenantsResult = throwError(() => new HttpErrorResponse({ status: 403 }));
    const { el } = render();

    expect(el.textContent).toContain('No tienes un permiso de plataforma');
    expect(el.textContent).not.toContain('secret detail');
  });

  it('shows the empty state', () => {
    api.tenantsResult = of({ items: [], page: 1, pageSize: 25, total: 0 });
    const { el } = render();
    expect(text(el, 'empty')).toContain('Solo aparecen tenants con consumo registrado');
  });
});
