import { HttpErrorResponse } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { Observable, of, throwError } from 'rxjs';
import { PLATFORM_ROLES } from '../core/platform-permissions';
import { PlatformSessionService } from '../core/platform-session.service';
import { fakePlatformSession } from '../core/testing/fake-platform-session';
import { AuditScope, PlatformAuditApiService, PlatformAuditComponent, PlatformAuditPage } from './platform-audit.component';

const RECORD = {
  id: 'r1',
  actorUserId: '55555555-5555-4555-8555-555555555555',
  permission: 'platform.billing.payments.confirm',
  action: 'billing.admin.payment_confirmed',
  resourceType: 'payment',
  resourceId: null,
  targetTenantId: '66666666-6666-4666-8666-666666666666',
  targetUserId: null,
  category: 'Billing',
  outcome: 'Succeeded',
  reason: 'Transferencia verificada',
  occurredAtUtc: '2026-12-07T10:00:00Z',
  correlationId: 'trace-1234567890'
};

class FakeApi {
  calls: { scope: AuditScope; page: number }[] = [];
  result: Observable<PlatformAuditPage> = of({ items: [RECORD], page: 1, pageSize: 50, totalCount: 1 });
  page(scope: AuditScope, page: number) {
    this.calls.push({ scope, page });
    return this.result;
  }
}

describe('PlatformAuditComponent (SA-09 over SA-08)', () => {
  let api: FakeApi;
  let session: ReturnType<typeof fakePlatformSession>;

  beforeEach(async () => {
    api = new FakeApi();
    session = fakePlatformSession();
    await TestBed.configureTestingModule({
      imports: [PlatformAuditComponent],
      providers: [provideRouter([]), { provide: PlatformAuditApiService, useValue: api }, { provide: PlatformSessionService, useValue: session }]
    }).compileComponents();
  });

  function render() {
    const fixture = TestBed.createComponent(PlatformAuditComponent);
    fixture.detectChanges();
    return { fixture, cmp: fixture.componentInstance, el: fixture.nativeElement as HTMLElement };
  }

  it('offers every scope to a superadmin and starts with the whole platform', () => {
    const { el, cmp } = render();
    expect(cmp.scopes().map(s => s.scope)).toEqual(['all', 'support', 'billing']);
    expect(api.calls).toEqual([{ scope: 'all', page: 1 }]);
    expect(el.textContent).toContain('billing.admin.payment_confirmed');
    expect(el.textContent).toContain('Transferencia verificada');
    expect(el.textContent).toContain('Correcto');
    const link = el.querySelector('a[href^="/platform-admin/tenants"]');
    expect(link?.getAttribute('href')).toBe(`/platform-admin/tenants?tenant=${RECORD.targetTenantId}`);
  });

  it('a billing operator only reads the billing scope', () => {
    session.roles.set([PLATFORM_ROLES.billing]);
    const { el, cmp } = render();
    expect(cmp.scopes().map(s => s.scope)).toEqual(['billing']);
    expect(api.calls).toEqual([{ scope: 'billing', page: 1 }]);
    expect(el.querySelector('[role="tablist"]')).toBeNull();
  });

  it('a support operator only reads the support scope', () => {
    session.roles.set([PLATFORM_ROLES.support]);
    const { cmp } = render();
    expect(cmp.scopes().map(s => s.scope)).toEqual(['support']);
    expect(api.calls[0].scope).toBe('support');
  });

  it('shows a safe message on 403', () => {
    api.result = throwError(() => new HttpErrorResponse({ status: 403, error: { detail: 'internal' } }));
    const { el } = render();
    expect(el.textContent).toContain('No tienes un permiso de plataforma');
    expect(el.textContent).not.toContain('internal');
  });
});
