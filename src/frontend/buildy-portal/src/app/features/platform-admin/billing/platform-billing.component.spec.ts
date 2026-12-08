import { HttpErrorResponse } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { provideNoopAnimations } from '@angular/platform-browser/animations';
import { Observable, of, throwError } from 'rxjs';
import { PLATFORM_ROLES } from '../core/platform-permissions';
import { PlatformSessionService } from '../core/platform-session.service';
import { fakePlatformSession } from '../core/testing/fake-platform-session';
import { PlatformBillingApiService, platformBillingError } from './platform-billing-api.service';
import { PlatformBillingComponent } from './platform-billing.component';
import { AdminPage, AdminPaymentActionResult, AdminPaymentRow, PaymentFilters, paymentState } from './platform-billing.models';

const TENANT = '11111111-1111-4111-8111-111111111111';

function payment(over: Partial<AdminPaymentRow> = {}): AdminPaymentRow {
  return {
    paymentId: 'p1',
    tenantId: TENANT,
    subscriptionId: 's1',
    providerReference: 'manual-abc',
    purpose: 'PlanChange',
    status: 'Pending',
    isExpired: false,
    planCode: 'pro',
    amountMinorUnits: 1900,
    currency: 'USD',
    createdAt: '2026-12-01T00:00:00Z',
    dueAt: '2026-12-08T00:00:00Z',
    confirmedAt: null,
    ...over
  };
}

class FakeApi {
  rows: AdminPaymentRow[] = [
    payment(),
    payment({ paymentId: 'p2', providerReference: 'manual-ok', status: 'Confirmed' }),
    payment({ paymentId: 'p3', providerReference: 'manual-no', status: 'Cancelled' }),
    payment({ paymentId: 'p4', providerReference: 'manual-old', isExpired: true })
  ];
  lastFilters: PaymentFilters | null = null;
  confirmCalls: { tenantId: string; reference: string; reason: string }[] = [];
  confirmResult: Observable<AdminPaymentActionResult> | null = null;
  searchError: unknown = null;

  searchPayments(filters: PaymentFilters): Observable<AdminPage<AdminPaymentRow>> {
    this.lastFilters = filters;
    if (this.searchError) return throwError(() => this.searchError);
    const items = this.rows.filter(r => !filters.status || r.status === filters.status);
    return of({ items, page: 1, pageSize: 25, total: items.length });
  }

  searchSubscriptions() {
    return of({ items: [], page: 1, pageSize: 25, total: 0 });
  }

  getTenant() {
    return of({ tenantId: TENANT, subscription: null, effectivePlanCode: 'free', limits: { Websites: 1 }, recentPayments: [] });
  }

  confirmPayment(tenantId: string, reference: string, reason: string): Observable<AdminPaymentActionResult> {
    this.confirmCalls.push({ tenantId, reference, reason });
    return this.confirmResult ?? of({
      payment: payment({ status: 'Confirmed' }),
      subscription: { id: 's1', planCode: 'pro', status: 'Active', currentPeriodStart: '', currentPeriodEnd: '', cancelAtPeriodEnd: false, pendingPlanCode: null, pendingPaymentReference: null },
      changed: true
    });
  }
}

describe('PlatformBillingComponent (SA-06)', () => {
  let api: FakeApi;
  let session: ReturnType<typeof fakePlatformSession>;

  beforeEach(async () => {
    api = new FakeApi();
    session = fakePlatformSession([PLATFORM_ROLES.billing]);
    await TestBed.configureTestingModule({
      imports: [PlatformBillingComponent],
      providers: [
        provideNoopAnimations(),
        { provide: PlatformBillingApiService, useValue: api },
        { provide: PlatformSessionService, useValue: session }
      ]
    }).compileComponents();
  });

  it('hides payment and subscription actions from an operator without those permissions (SA-09)', () => {
    session.roles.set([PLATFORM_ROLES.support]); // no billing permission at all
    const subscription = { id: 's1', planCode: 'pro', status: 'Active' as const, currentPeriodStart: '', currentPeriodEnd: '', cancelAtPeriodEnd: false, pendingPlanCode: null, pendingPaymentReference: null };
    api.getTenant = () => of({ tenantId: TENANT, subscription, effectivePlanCode: 'pro', limits: { Websites: 3 }, recentPayments: [] }) as never;
    const { el, cmp, fixture } = render();
    cmp.paymentStatus = '';
    cmp.loadPayments(1);
    cmp.openTenant(TENANT);
    fixture.detectChanges();

    expect(el.querySelectorAll('[data-testid^="payment-"]').length).toBe(4);
    expect(el.querySelector('[data-testid^="confirm-"]')).toBeNull();
    expect(el.querySelector('[data-testid^="reject-"]')).toBeNull();
    expect(el.querySelector('[data-testid="plan-change"]')).toBeNull();
  });

  function render() {
    const fixture = TestBed.createComponent(PlatformBillingComponent);
    fixture.detectChanges();
    return { fixture, el: fixture.nativeElement as HTMLElement, cmp: fixture.componentInstance };
  }

  it('starts with pending requests and distinguishes the real payment states', () => {
    expect(paymentState({ status: 'Pending', isExpired: false }).label).toBe('Pendiente');
    expect(paymentState({ status: 'Pending', isExpired: true }).label).toBe('Pendiente vencido');
    expect(paymentState({ status: 'Confirmed', isExpired: false }).label).toBe('Confirmado');
    expect(paymentState({ status: 'Cancelled', isExpired: false }).label).toBe('Cancelado / rechazado');

    const { el, cmp, fixture } = render();
    expect(api.lastFilters?.status).toBe('Pending');

    cmp.paymentStatus = '';
    cmp.loadPayments(1);
    fixture.detectChanges();
    expect(el.querySelectorAll('[data-testid^="payment-"]').length).toBe(4);
    // Only a pending, non-expired request can be confirmed; pending ones can be rejected.
    expect(el.querySelector('[data-testid="confirm-manual-abc"]')).toBeTruthy();
    expect(el.querySelector('[data-testid="confirm-manual-ok"]')).toBeNull();
    expect(el.querySelector('[data-testid="confirm-manual-no"]')).toBeNull();
    expect(el.querySelector('[data-testid="confirm-manual-old"]')).toBeNull();
    expect(el.querySelector('[data-testid="reject-manual-old"]')).toBeTruthy();
  });

  it('does not run a critical action without a reason and an explicit acknowledgement', () => {
    const { cmp, fixture } = render();
    cmp.askConfirm(payment());
    fixture.detectChanges();

    expect(cmp.canRun()).toBe(false);
    cmp.reason = 'ok';
    cmp.acknowledged = true;
    expect(cmp.canRun()).toBe(false); // reason too short
    cmp.reason = 'Transferencia verificada';
    cmp.acknowledged = false;
    expect(cmp.canRun()).toBe(false); // not acknowledged
    cmp.run();
    expect(api.confirmCalls).toHaveLength(0);

    cmp.acknowledged = true;
    cmp.run();
    fixture.detectChanges();
    expect(api.confirmCalls).toEqual([{ tenantId: TENANT, reference: 'manual-abc', reason: 'Transferencia verificada' }]);
    expect(cmp.action()).toBeNull();
    expect(cmp.notice()?.text).toContain('confirmado');
  });

  it('reports an idempotent repeat as "already confirmed"', () => {
    api.confirmResult = of({
      payment: payment({ status: 'Confirmed' }),
      subscription: { id: 's1', planCode: 'pro', status: 'Active', currentPeriodStart: '', currentPeriodEnd: '', cancelAtPeriodEnd: false, pendingPlanCode: null, pendingPaymentReference: null },
      changed: false
    });
    const { cmp } = render();
    cmp.askConfirm(payment());
    cmp.reason = 'Reintento del operador';
    cmp.acknowledged = true;
    cmp.run();
    expect(cmp.notice()?.text).toContain('ya estaba confirmado');
  });

  it('keeps the dialog open and shows a safe message when the API refuses (403)', () => {
    api.confirmResult = throwError(() => new HttpErrorResponse({ status: 403, error: { title: 'x', detail: 'tenant secret detail' } }));
    const { cmp, fixture, el } = render();
    cmp.askConfirm(payment());
    cmp.reason = 'Transferencia verificada';
    cmp.acknowledged = true;
    cmp.run();
    fixture.detectChanges();

    expect(cmp.action()).not.toBeNull();
    expect(cmp.actionError()).toBe('No tienes un permiso de plataforma para esta acción.');
    expect(el.textContent).not.toContain('tenant secret detail');
  });

  it('shows load errors and translates Billing conflicts', () => {
    api.searchError = new HttpErrorResponse({ status: 401 });
    const { el, fixture } = render();
    fixture.detectChanges();
    expect(el.textContent).toContain('Tu sesión expiró');

    const conflict = new HttpErrorResponse({ status: 409, error: { title: 'billing.admin.payment_cancelled' } });
    expect(platformBillingError(conflict)).toContain('no se puede confirmar');
  });

  it('opens a tenant from the ?tenant= query param (link from the usage dashboard)', () => {
    const fixture = TestBed.createComponent(PlatformBillingComponent);
    fixture.componentRef.setInput('tenant', TENANT);
    fixture.detectChanges();

    expect(api.lastFilters).toEqual(expect.objectContaining({ tenantId: TENANT, status: undefined }));
    expect(fixture.componentInstance.tenant()?.tenantId).toBe(TENANT);
  });

  it('rejects a tenant filter that is not a GUID without calling the API', () => {
    const { cmp } = render();
    api.lastFilters = null;
    cmp.paymentTenant = 'acme';
    cmp.loadPayments(1);
    expect(api.lastFilters).toBeNull();
    expect(cmp.loadError()).toContain('GUID');
  });
});
