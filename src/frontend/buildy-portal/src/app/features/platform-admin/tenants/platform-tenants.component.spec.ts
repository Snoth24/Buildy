import { HttpErrorResponse } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { provideNoopAnimations } from '@angular/platform-browser/animations';
import { provideRouter } from '@angular/router';
import { Observable, of, throwError } from 'rxjs';
import { PLATFORM_ROLES } from '../core/platform-permissions';
import { PlatformSessionService } from '../core/platform-session.service';
import { fakePlatformSession } from '../core/testing/fake-platform-session';
import { DirectoryPage, PlatformTenantDetail, PlatformTenantListItem, PlatformTenantsApiService, TenantSearch } from './platform-tenants-api.service';
import { PlatformTenantsComponent } from './platform-tenants.component';

const ID = '33333333-3333-4333-8333-333333333333';

function detail(over: Partial<PlatformTenantDetail> = {}): PlatformTenantDetail {
  return {
    id: ID,
    name: 'Veterinaria Patitas',
    status: 'Active',
    createdAt: '2026-12-01T15:04:05Z',
    statusChangedAt: null,
    statusReason: null,
    owners: [{ userId: 'u1', displayName: 'Ana', email: 'ana@example.com' }],
    activeMembers: 3,
    inactiveMembers: 1,
    subscriptionAvailable: false,
    subscription: null,
    ...over
  };
}

class FakeApi {
  lastSearch: TenantSearch | null = null;
  detailCalls = 0;
  current = detail();
  suspendResult: Observable<PlatformTenantDetail> | null = null;
  suspendCalls: { id: string; reason: string }[] = [];

  search(query: TenantSearch): Observable<DirectoryPage<PlatformTenantListItem>> {
    this.lastSearch = query;
    return of({
      items: [{ id: ID, name: 'Veterinaria Patitas', status: 'Active', createdAt: '2026-12-01T15:04:05Z', activeMembers: 3, maskedOwnerEmail: 'a***@example.com' }],
      page: 1, pageSize: 20, totalItems: 1, totalPages: 1
    });
  }
  getTenant() { this.detailCalls++; return of(this.current); }
  suspend(id: string, reason: string) {
    this.suspendCalls.push({ id, reason });
    return this.suspendResult ?? of(detail({ status: 'Suspended', statusReason: reason }));
  }
  reactivate() { return of(detail()); }
}

describe('PlatformTenantsComponent (SA-09 over SA-03)', () => {
  let api: FakeApi;
  let session: ReturnType<typeof fakePlatformSession>;

  beforeEach(async () => {
    api = new FakeApi();
    session = fakePlatformSession();
    await TestBed.configureTestingModule({
      imports: [PlatformTenantsComponent],
      providers: [provideNoopAnimations(), provideRouter([]), { provide: PlatformTenantsApiService, useValue: api }, { provide: PlatformSessionService, useValue: session }]
    }).compileComponents();
  });

  function render(tenant?: string) {
    const fixture = TestBed.createComponent(PlatformTenantsComponent);
    if (tenant) fixture.componentRef.setInput('tenant', tenant);
    fixture.detectChanges();
    return { fixture, cmp: fixture.componentInstance, el: fixture.nativeElement as HTMLElement };
  }

  it('lists masked owner emails and opens the detail only on demand', () => {
    const { cmp, fixture, el } = render();
    expect(api.lastSearch).toEqual({ search: undefined, status: undefined, sort: 'createdAt', descending: true, page: 1, pageSize: 20 });
    expect(el.textContent).toContain('a***@example.com');
    expect(el.textContent).not.toContain('ana@example.com');
    expect(api.detailCalls).toBe(0);

    cmp.open(ID);
    fixture.detectChanges();
    expect(el.textContent).toContain('ana@example.com');
    expect(el.querySelector('[data-testid="tenant-subscription"]')?.textContent).toContain('Dato no disponible');
  });

  it('shows the subscription when Billing provides it, and Free when there is none', () => {
    api.current = detail({ subscriptionAvailable: true, subscription: { planCode: 'pro', planName: 'Pro', status: 'Active', currentPeriodEndUtc: '2027-01-01T00:00:00Z' } });
    const { el } = render(ID);
    expect(el.querySelector('[data-testid="tenant-subscription"]')?.textContent).toContain('Pro');

    api.current = detail({ subscriptionAvailable: true, subscription: null });
    const other = render(ID);
    expect(other.el.querySelector('[data-testid="tenant-subscription"]')?.textContent).toContain('Free (sin suscripción)');
  });

  it('suspends only with a reason and an acknowledgement', () => {
    const { cmp, fixture, el } = render(ID);
    el.querySelector<HTMLElement>('[data-testid="tenant-suspend"] button')!.click();
    fixture.detectChanges();
    expect(cmp.action()?.title).toBe('Suspender tenant');

    cmp.run('Contracargos repetidos'); // the dialog only emits after reason + ack (see reason-dialog spec)
    fixture.detectChanges();
    expect(api.suspendCalls).toEqual([{ id: ID, reason: 'Contracargos repetidos' }]);
    expect(cmp.detail()?.status).toBe('Suspended');
    expect(cmp.notice()?.text).toContain('suspendido');
    expect(el.querySelector('[data-testid="tenant-reactivate"]')).toBeTruthy();
  });

  it('on 409 closes the dialog, explains and reloads the detail', () => {
    api.suspendResult = throwError(() => new HttpErrorResponse({ status: 409, error: { title: 'platform.tenant_already_suspended' } }));
    const { cmp } = render(ID);
    const before = api.detailCalls;
    cmp.askSuspend(cmp.detail()!);
    cmp.run('Contracargos repetidos');

    expect(cmp.action()).toBeNull();
    expect(cmp.notice()).toEqual({ text: 'El tenant ya estaba suspendido. Se recargó su estado.', error: true });
    expect(api.detailCalls).toBe(before + 1);
  });

  it('keeps the dialog open with a safe message on other errors', () => {
    api.suspendResult = throwError(() => new HttpErrorResponse({ status: 403, error: { title: 'x', detail: 'internal detail' } }));
    const { cmp } = render(ID);
    cmp.askSuspend(cmp.detail()!);
    cmp.run('Contracargos repetidos');
    expect(cmp.action()).not.toBeNull();
    expect(cmp.actionError()).toBe('No tienes un permiso de plataforma para esta acción.');
  });

  it('hides suspend/reactivate and billing links without the permissions', () => {
    session.roles.set([PLATFORM_ROLES.support]); // tenants.read only
    const { el } = render(ID);
    expect(el.querySelector('[data-testid="tenant-detail"]')).toBeTruthy();
    expect(el.querySelector('[data-testid="tenant-suspend"]')).toBeNull();
    expect(el.textContent).not.toContain('Ver billing');
    expect(el.textContent).toContain('Ver consumo');
  });
});
