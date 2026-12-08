/**
 * Platform admin — subscriptions and manual payments (SA-06).
 *
 * Two lists (payment requests, subscriptions) with filters and server paging, a tenant detail
 * panel, and actions that need a reason and an explicit confirmation: confirm or reject a
 * payment, request a plan change, schedule a cancellation. The API authorizes every call with a
 * platform permission; this page never decides access. The /platform-admin shell, navigation
 * and permission-based visibility come with SA-09.
 */

import { ChangeDetectionStrategy, Component, OnInit, computed, inject, input, signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { Observable } from 'rxjs';
import { FormsModule } from '@angular/forms';
import { ButtonModule } from 'primeng/button';
import { DialogModule } from 'primeng/dialog';
import { TagModule } from 'primeng/tag';
import { PLATFORM_PERMISSIONS } from '../core/platform-permissions';
import { PlatformSessionService } from '../core/platform-session.service';
import { PlatformBillingApiService, platformBillingError } from './platform-billing-api.service';
import {
  AdminPage,
  AdminPaymentRow,
  AdminSubscriptionRow,
  AdminTenantBilling,
  PaymentStatus,
  REASON_MAX,
  REASON_MIN,
  SubscriptionStatus,
  formatAmount,
  paymentState
} from './platform-billing.models';

type Tab = 'payments' | 'subscriptions';
type ActionKind = 'confirm' | 'reject' | 'plan-change' | 'cancel';

interface PendingAction {
  kind: ActionKind;
  tenantId: string;
  reference?: string;
  planCode?: string;
  title: string;
  effect: string;
}

const PAGE_SIZE = 25;
const GUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;

@Component({
  selector: 'app-platform-billing',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DatePipe, FormsModule, ButtonModule, DialogModule, TagModule],
  template: `
    <header class="head">
      <div>
        <h1>Suscripciones y pagos manuales</h1>
        <p class="muted">
          Los pagos se acreditan manualmente: un plan de pago no concede límites hasta que se confirma su pago.
          No hay cobro automático ni facturas.
        </p>
      </div>
    </header>

    <div class="tabs" role="tablist" aria-label="Vistas">
      <button type="button" role="tab" [attr.aria-selected]="tab() === 'payments'" [class.on]="tab() === 'payments'" (click)="setTab('payments')" data-testid="tab-payments">
        Solicitudes de pago
      </button>
      <button type="button" role="tab" [attr.aria-selected]="tab() === 'subscriptions'" [class.on]="tab() === 'subscriptions'" (click)="setTab('subscriptions')" data-testid="tab-subscriptions">
        Suscripciones
      </button>
    </div>

    @if (notice(); as n) {
      <div class="notice" [class.error]="n.error" role="status" aria-live="polite" data-testid="notice">{{ n.text }}</div>
    }

    @if (tab() === 'payments') {
      <form class="filters" (ngSubmit)="loadPayments(1)" aria-label="Filtros de pagos">
        <label>Estado
          <select name="pstatus" [(ngModel)]="paymentStatus" data-testid="filter-payment-status">
            <option value="">Todos</option>
            <option value="Pending">Pendientes</option>
            <option value="Confirmed">Confirmados</option>
            <option value="Cancelled">Cancelados / rechazados</option>
          </select>
        </label>
        <label>Tenant (ID)<input name="ptenant" [(ngModel)]="paymentTenant" placeholder="GUID del tenant" /></label>
        <label>Referencia<input name="pref" [(ngModel)]="paymentReference" placeholder="manual-…" /></label>
        <p-button type="submit" label="Buscar" icon="pi pi-search" size="small" />
      </form>

      @if (loading()) {
        <p class="state" role="status">Cargando…</p>
      } @else if (loadError(); as e) {
        <p class="state error" role="alert">{{ e }} <button type="button" class="link" (click)="loadPayments(payments()?.page ?? 1)">Reintentar</button></p>
      } @else if (payments(); as page) {
        @if (page.items.length === 0) {
          <p class="state" data-testid="empty">No hay solicitudes de pago con esos filtros.</p>
        } @else {
          <table class="grid" data-testid="payments-table">
            <thead>
              <tr><th>Estado</th><th>Tenant</th><th>Referencia</th><th>Motivo</th><th>Plan</th><th>Monto</th><th>Creado</th><th>Vence</th><th><span class="sr-only">Acciones</span></th></tr>
            </thead>
            <tbody>
              @for (p of page.items; track p.paymentId) {
                <tr [attr.data-testid]="'payment-' + p.providerReference">
                  <td><p-tag [value]="state(p).label" [severity]="state(p).severity" /></td>
                  <td><button type="button" class="link mono" (click)="openTenant(p.tenantId)">{{ short(p.tenantId) }}</button></td>
                  <td class="mono">{{ p.providerReference }}</td>
                  <td>{{ p.purpose === 'Renewal' ? 'Renovación' : 'Cambio de plan' }}</td>
                  <td>{{ p.planCode }}</td>
                  <td>{{ amount(p) }}</td>
                  <td>{{ p.createdAt | date: 'short' }}</td>
                  <td>{{ p.dueAt | date: 'short' }}</td>
                  <td class="actions">
                    @if (p.status === 'Pending' && !p.isExpired && canConfirm()) {
                      <p-button label="Confirmar" size="small" severity="success" (onClick)="askConfirm(p)" [attr.data-testid]="'confirm-' + p.providerReference" />
                    }
                    @if (p.status === 'Pending' && canConfirm()) {
                      <p-button label="Rechazar" size="small" severity="danger" [outlined]="true" (onClick)="askReject(p)" [attr.data-testid]="'reject-' + p.providerReference" />
                    }
                  </td>
                </tr>
              }
            </tbody>
          </table>
          <nav class="pager" aria-label="Paginación de pagos">
            <button type="button" [disabled]="page.page <= 1" (click)="loadPayments(page.page - 1)">Anterior</button>
            <span>Página {{ page.page }} de {{ pages(page) }} · {{ page.total }} resultados</span>
            <button type="button" [disabled]="page.page >= pages(page)" (click)="loadPayments(page.page + 1)">Siguiente</button>
          </nav>
        }
      }
    } @else {
      <form class="filters" (ngSubmit)="loadSubscriptions(1)" aria-label="Filtros de suscripciones">
        <label>Tenant (ID)<input name="stenant" [(ngModel)]="subTenant" placeholder="GUID del tenant" /></label>
        <label>Plan
          <select name="splan" [(ngModel)]="subPlan">
            <option value="">Todos</option><option value="free">Free</option><option value="pro">Pro</option><option value="business">Business</option>
          </select>
        </label>
        <label>Estado
          <select name="sstatus" [(ngModel)]="subStatus">
            <option value="">Todos</option><option value="Active">Activa</option><option value="PastDue">Vencida</option><option value="Cancelled">Cancelada</option>
          </select>
        </label>
        <label class="check"><input type="checkbox" name="spending" [(ngModel)]="subPending" /> Con pago pendiente</label>
        <p-button type="submit" label="Buscar" icon="pi pi-search" size="small" />
      </form>

      @if (loading()) {
        <p class="state" role="status">Cargando…</p>
      } @else if (loadError(); as e) {
        <p class="state error" role="alert">{{ e }} <button type="button" class="link" (click)="loadSubscriptions(subscriptions()?.page ?? 1)">Reintentar</button></p>
      } @else if (subscriptions(); as page) {
        @if (page.items.length === 0) {
          <p class="state" data-testid="empty">No hay suscripciones con esos filtros. Los tenants que nunca usaron Billing están en Free y no aparecen aquí.</p>
        } @else {
          <table class="grid" data-testid="subscriptions-table">
            <thead><tr><th>Tenant</th><th>Plan</th><th>Estado</th><th>Periodo</th><th>Cambio pendiente</th><th>Cancelación</th></tr></thead>
            <tbody>
              @for (s of page.items; track s.subscriptionId) {
                <tr>
                  <td><button type="button" class="link mono" (click)="openTenant(s.tenantId)">{{ short(s.tenantId) }}</button></td>
                  <td>{{ s.planName }}</td>
                  <td><p-tag [value]="subscriptionLabel(s.status)" [severity]="s.status === 'Active' ? 'success' : 'danger'" /></td>
                  <td>{{ s.currentPeriodStart | date: 'shortDate' }} – {{ s.currentPeriodEnd | date: 'shortDate' }}</td>
                  <td>{{ s.pendingPlanCode ? s.pendingPlanCode + ' (pago pendiente)' : '—' }}</td>
                  <td>{{ s.cancelAtPeriodEnd ? 'Al fin del periodo' : '—' }}</td>
                </tr>
              }
            </tbody>
          </table>
          <nav class="pager" aria-label="Paginación de suscripciones">
            <button type="button" [disabled]="page.page <= 1" (click)="loadSubscriptions(page.page - 1)">Anterior</button>
            <span>Página {{ page.page }} de {{ pages(page) }} · {{ page.total }} resultados</span>
            <button type="button" [disabled]="page.page >= pages(page)" (click)="loadSubscriptions(page.page + 1)">Siguiente</button>
          </nav>
        }
      }
    }

    @if (tenant(); as t) {
      <section class="detail" aria-label="Billing del tenant" data-testid="tenant-detail">
        <header>
          <h2>Tenant <span class="mono">{{ t.tenantId }}</span></h2>
          <button type="button" class="link" (click)="tenant.set(null)">Cerrar</button>
        </header>
        <dl>
          <dt>Plan efectivo</dt><dd>{{ t.effectivePlanCode }}</dd>
          @if (t.subscription; as s) {
            <dt>Estado</dt><dd>{{ subscriptionLabel(s.status) }}{{ s.cancelAtPeriodEnd ? ' · se cancela al fin del periodo' : '' }}</dd>
            <dt>Periodo</dt><dd>{{ s.currentPeriodStart | date: 'mediumDate' }} – {{ s.currentPeriodEnd | date: 'mediumDate' }}</dd>
            <dt>Cambio pendiente</dt><dd>{{ s.pendingPlanCode ? s.pendingPlanCode + ' (sin límites hasta confirmar el pago)' : 'Ninguno' }}</dd>
          } @else {
            <dt>Suscripción</dt><dd>Sin suscripción: Free implícito.</dd>
          }
          <dt>Límites vigentes</dt>
          <dd>
            @for (l of limits(t); track l.key) { <span class="chip">{{ l.key }}: {{ l.value }}</span> }
          </dd>
        </dl>

        @if (t.subscription && canWriteSubscriptions()) {
          <div class="detail-actions">
            <label>Nuevo plan
              <select [(ngModel)]="planToRequest" name="newplan" data-testid="plan-select">
                <option value="free">Free</option><option value="pro">Pro</option><option value="business">Business</option>
              </select>
            </label>
            <p-button label="Solicitar cambio de plan" size="small" (onClick)="askPlanChange(t.tenantId)" data-testid="plan-change" />
            <p-button label="Cancelar al fin del periodo" size="small" severity="danger" [outlined]="true" (onClick)="askCancel(t.tenantId)" data-testid="cancel-subscription" />
          </div>
        }

        <h3>Últimas solicitudes de pago</h3>
        @if (t.recentPayments.length) {
          <ul class="payments">
            @for (p of t.recentPayments; track p.paymentId) {
              <li><p-tag [value]="state(p).label" [severity]="state(p).severity" /> <span class="mono">{{ p.providerReference }}</span> · {{ p.planCode }} · {{ amount(p) }} · {{ p.createdAt | date: 'short' }}</li>
            }
          </ul>
        } @else {
          <p class="muted">Sin solicitudes de pago.</p>
        }
      </section>
    }

    <p-dialog [visible]="!!action()" (visibleChange)="$event || closeAction()" [modal]="true" [closable]="!busy()" [header]="action()?.title ?? ''" [style]="{ width: 'min(520px, 95vw)' }">
      @if (action(); as a) {
        <p class="effect" data-testid="action-effect">{{ a.effect }}</p>
        <p class="mono small">Tenant {{ a.tenantId }}@if (a.reference) { · {{ a.reference }} }</p>
        <label class="full">Motivo (obligatorio, queda en la auditoría)
          <textarea rows="3" [maxLength]="reasonMax" [(ngModel)]="reason" name="reason" data-testid="action-reason"></textarea>
        </label>
        <label class="check"><input type="checkbox" [(ngModel)]="acknowledged" name="ack" data-testid="action-ack" /> Entiendo el efecto de esta acción</label>
        @if (actionError(); as e) { <p class="error" role="alert" data-testid="action-error">{{ e }}</p> }
        <div class="dialog-actions">
          <p-button label="Volver" [text]="true" (onClick)="closeAction()" [disabled]="busy()" />
          <p-button [label]="busy() ? 'Procesando…' : 'Confirmar acción'" (onClick)="run()" [disabled]="!canRun()" data-testid="action-run" />
        </div>
      }
    </p-dialog>
  `,
  styles: [`
    :host { display: block; padding: 1.5rem; max-width: 1200px; margin: 0 auto; }
    h1 { margin: 0 0 0.25rem; font-size: 1.4rem; }
    .muted { color: #64748b; margin: 0; font-size: 0.85rem; }
    .tabs { display: flex; gap: 0.25rem; margin: 1rem 0; border-bottom: 1px solid #e2e8f0; }
    .tabs button { border: none; background: none; padding: 0.55rem 0.9rem; cursor: pointer; font: inherit; color: #475569; border-bottom: 2px solid transparent; }
    .tabs button.on { color: #4f46e5; border-bottom-color: #4f46e5; font-weight: 600; }
    .filters { display: flex; flex-wrap: wrap; align-items: flex-end; gap: 0.75rem; margin-bottom: 1rem; }
    label { display: flex; flex-direction: column; gap: 0.2rem; font-size: 0.8rem; color: #475569; }
    label.check { flex-direction: row; align-items: center; gap: 0.4rem; }
    input:not([type=checkbox]), select, textarea { border: 1px solid #cbd5e1; border-radius: 0.4rem; padding: 0.4rem 0.5rem; font: inherit; font-size: 0.85rem; }
    .grid { width: 100%; border-collapse: collapse; font-size: 0.85rem; background: #fff; }
    .grid th, .grid td { text-align: left; padding: 0.5rem; border-bottom: 1px solid #e2e8f0; vertical-align: middle; }
    .grid th { background: #f8fafc; font-weight: 600; color: #334155; }
    .actions { display: flex; gap: 0.35rem; justify-content: flex-end; }
    .mono { font-family: ui-monospace, monospace; font-size: 0.8rem; }
    .small { font-size: 0.75rem; color: #64748b; }
    .link { border: none; background: none; color: #4f46e5; cursor: pointer; padding: 0; text-decoration: underline; font: inherit; }
    .state { padding: 1.5rem; text-align: center; color: #64748b; background: #fff; border-radius: 0.5rem; }
    .error { color: #b91c1c; }
    .notice { padding: 0.6rem 0.8rem; border-radius: 0.45rem; background: #ecfdf5; color: #065f46; margin-bottom: 0.75rem; font-size: 0.85rem; }
    .notice.error { background: #fef2f2; color: #991b1b; }
    .pager { display: flex; gap: 0.75rem; align-items: center; justify-content: flex-end; margin-top: 0.6rem; font-size: 0.8rem; }
    .pager button { border: 1px solid #cbd5e1; background: #fff; border-radius: 0.35rem; padding: 0.25rem 0.6rem; cursor: pointer; }
    .pager button:disabled { opacity: 0.5; cursor: default; }
    .detail { margin-top: 1.5rem; background: #fff; border: 1px solid #e2e8f0; border-radius: 0.6rem; padding: 1rem 1.25rem; }
    .detail header { display: flex; justify-content: space-between; align-items: center; }
    .detail h2 { font-size: 1rem; margin: 0; }
    .detail h3 { font-size: 0.9rem; margin: 1rem 0 0.4rem; }
    dl { display: grid; grid-template-columns: max-content 1fr; gap: 0.35rem 1rem; font-size: 0.85rem; }
    dt { color: #64748b; }
    dd { margin: 0; }
    .chip { display: inline-block; background: #f1f5f9; border-radius: 999px; padding: 0.1rem 0.55rem; margin: 0 0.3rem 0.3rem 0; font-size: 0.75rem; }
    .detail-actions { display: flex; flex-wrap: wrap; gap: 0.6rem; align-items: flex-end; margin-top: 0.75rem; }
    .payments { list-style: none; padding: 0; margin: 0; display: flex; flex-direction: column; gap: 0.35rem; font-size: 0.8rem; }
    .effect { margin-top: 0; }
    .full textarea { width: 100%; box-sizing: border-box; }
    .dialog-actions { display: flex; justify-content: flex-end; gap: 0.5rem; margin-top: 1rem; }
    .sr-only { position: absolute; width: 1px; height: 1px; overflow: hidden; clip: rect(0 0 0 0); }
    @media (max-width: 760px) { .grid { display: block; overflow-x: auto; } }
  `]
})
export class PlatformBillingComponent implements OnInit {
  private readonly api = inject(PlatformBillingApiService);
  private readonly session = inject(PlatformSessionService);

  /** UI only: the API checks the same permissions on every call. */
  canConfirm(): boolean { return this.session.has(PLATFORM_PERMISSIONS.billingPaymentsConfirm); }
  canWriteSubscriptions(): boolean { return this.session.has(PLATFORM_PERMISSIONS.billingSubscriptionsWrite); }

  /** Query param ?tenant= (router input binding). */
  readonly tenantParam = input<string | undefined>(undefined, { alias: 'tenant' });
  readonly reasonMax = REASON_MAX;
  readonly tab = signal<Tab>('payments');
  readonly loading = signal(false);
  readonly loadError = signal<string | null>(null);
  readonly payments = signal<AdminPage<AdminPaymentRow> | null>(null);
  readonly subscriptions = signal<AdminPage<AdminSubscriptionRow> | null>(null);
  readonly tenant = signal<AdminTenantBilling | null>(null);
  readonly notice = signal<{ text: string; error: boolean } | null>(null);

  readonly action = signal<PendingAction | null>(null);
  readonly busy = signal(false);
  readonly actionError = signal<string | null>(null);
  readonly reasonValue = signal('');
  readonly acknowledgedValue = signal(false);
  readonly canRun = computed(() => {
    const length = this.reasonValue().trim().length;
    return !this.busy() && this.acknowledgedValue() && length >= REASON_MIN && length <= REASON_MAX;
  });

  // Filters (template-driven form state).
  paymentStatus: PaymentStatus | '' = 'Pending';
  paymentTenant = '';
  paymentReference = '';
  subTenant = '';
  subPlan = '';
  subStatus: SubscriptionStatus | '' = '';
  subPending = false;
  planToRequest = 'pro';

  get reason(): string { return this.reasonValue(); }
  set reason(value: string) { this.reasonValue.set(value ?? ''); }
  get acknowledged(): boolean { return this.acknowledgedValue(); }
  set acknowledged(value: boolean) { this.acknowledgedValue.set(!!value); }

  ngOnInit(): void {
    // ?tenant=<guid> (e.g. from the usage dashboard): that tenant's requests and its detail.
    const tenant = this.tenantParam()?.trim();
    if (tenant && GUID.test(tenant)) {
      this.paymentTenant = tenant;
      this.paymentStatus = '';
      this.openTenant(tenant);
    }
    this.loadPayments(1);
  }

  setTab(tab: Tab): void {
    this.tab.set(tab);
    if (tab === 'payments') this.loadPayments(1);
    else this.loadSubscriptions(1);
  }

  loadPayments(page: number): void {
    const tenantId = this.tenantFilter(this.paymentTenant);
    if (tenantId === false) return;
    this.fetch(
      this.api.searchPayments({
        status: this.paymentStatus || undefined,
        tenantId,
        reference: this.paymentReference.trim() || undefined,
        page,
        pageSize: PAGE_SIZE
      }),
      result => this.payments.set(result)
    );
  }

  loadSubscriptions(page: number): void {
    const tenantId = this.tenantFilter(this.subTenant);
    if (tenantId === false) return;
    this.fetch(
      this.api.searchSubscriptions({
        tenantId,
        planCode: this.subPlan || undefined,
        status: this.subStatus || undefined,
        hasPendingPayment: this.subPending ? true : undefined,
        page,
        pageSize: PAGE_SIZE
      }),
      result => this.subscriptions.set(result)
    );
  }

  openTenant(tenantId: string): void {
    this.api.getTenant(tenantId).subscribe({
      next: detail => this.tenant.set(detail),
      error: err => this.notice.set({ text: platformBillingError(err), error: true })
    });
  }

  askConfirm(p: AdminPaymentRow): void {
    this.open({
      kind: 'confirm',
      tenantId: p.tenantId,
      reference: p.providerReference,
      title: 'Confirmar pago manual',
      effect: p.purpose === 'Renewal'
        ? `Se renovará el plan ${p.planCode} por un periodo (${this.amount(p)}). Hazlo solo si verificaste el pago.`
        : `Se activará el plan ${p.planCode} y sus límites de inmediato (${this.amount(p)}). Hazlo solo si verificaste el pago.`
    });
  }

  askReject(p: AdminPaymentRow): void {
    this.open({
      kind: 'reject',
      tenantId: p.tenantId,
      reference: p.providerReference,
      title: 'Rechazar solicitud de pago',
      effect: 'Se cancelará la solicitud y su cambio pendiente; el tenant conserva su plan actual.'
    });
  }

  askPlanChange(tenantId: string): void {
    const plan = this.planToRequest;
    this.open({
      kind: 'plan-change',
      tenantId,
      planCode: plan,
      title: 'Solicitar cambio de plan',
      effect: plan === 'free'
        ? 'El tenant pasará a Free de inmediato y se cancelará cualquier pago pendiente.'
        : `Se creará una solicitud de pago manual para ${plan}. Los límites de ${plan} no se aplican hasta confirmar ese pago.`
    });
  }

  askCancel(tenantId: string): void {
    this.open({
      kind: 'cancel',
      tenantId,
      title: 'Cancelar al fin del periodo',
      effect: 'El plan de pago sigue activo hasta el fin del periodo actual; luego pasa a Free. Se cancela cualquier pago pendiente.'
    });
  }

  closeAction(): void {
    if (this.busy()) return;
    this.action.set(null);
  }

  run(): void {
    const a = this.action();
    if (!a || !this.canRun()) return;
    const reason = this.reasonValue().trim();
    this.busy.set(true);
    this.actionError.set(null);

    const done = (text: string) => {
      this.busy.set(false);
      this.action.set(null);
      this.notice.set({ text, error: false });
      this.refresh(a.tenantId);
    };
    const fail = (err: unknown) => {
      this.busy.set(false);
      this.actionError.set(platformBillingError(err));
    };

    switch (a.kind) {
      case 'confirm':
        this.api.confirmPayment(a.tenantId, a.reference!, reason).subscribe({
          next: r => done(r.changed ? `Pago ${a.reference} confirmado. Plan actual: ${r.subscription.planCode}.` : `El pago ${a.reference} ya estaba confirmado; no se cambió nada.`),
          error: fail
        });
        break;
      case 'reject':
        this.api.rejectPayment(a.tenantId, a.reference!, reason).subscribe({
          next: r => done(r.changed ? `Solicitud ${a.reference} rechazada. Plan actual: ${r.subscription.planCode}.` : `La solicitud ${a.reference} ya estaba cancelada.`),
          error: fail
        });
        break;
      case 'plan-change':
        this.api.requestPlanChange(a.tenantId, a.planCode!, reason).subscribe({
          next: r => done(r.payment
            ? `Solicitud de pago ${r.payment.providerReference} creada para ${a.planCode}. Pendiente de confirmación.`
            : `Plan actualizado a ${r.subscription.planCode}.`),
          error: fail
        });
        break;
      case 'cancel':
        this.api.cancelAtPeriodEnd(a.tenantId, reason).subscribe({
          next: () => done('Cancelación programada para el fin del periodo.'),
          error: fail
        });
        break;
    }
  }

  state(p: AdminPaymentRow) { return paymentState(p); }
  amount(p: AdminPaymentRow): string { return formatAmount(p.amountMinorUnits, p.currency); }
  short(id: string): string { return `${id.slice(0, 8)}…`; }
  pages(page: AdminPage<unknown>): number { return Math.max(1, Math.ceil(page.total / page.pageSize)); }
  subscriptionLabel(status: SubscriptionStatus): string {
    return status === 'Active' ? 'Activa' : status === 'PastDue' ? 'Vencida' : 'Cancelada';
  }
  limits(t: AdminTenantBilling): { key: string; value: number }[] {
    return Object.entries(t.limits).map(([key, value]) => ({ key, value }));
  }

  private open(action: PendingAction): void {
    this.reasonValue.set('');
    this.acknowledgedValue.set(false);
    this.actionError.set(null);
    this.notice.set(null);
    this.action.set(action);
  }

  private refresh(tenantId: string): void {
    if (this.tab() === 'payments') this.loadPayments(this.payments()?.page ?? 1);
    else this.loadSubscriptions(this.subscriptions()?.page ?? 1);
    if (this.tenant()?.tenantId === tenantId) this.openTenant(tenantId);
  }

  /** undefined: no filter; false: invalid (a message is shown). */
  private tenantFilter(value: string): string | undefined | false {
    const id = value.trim();
    if (!id) return undefined;
    if (GUID.test(id)) return id;
    this.loadError.set('El ID de tenant debe ser un GUID. Para buscar por nombre usa el directorio de tenants.');
    return false;
  }

  private fetch<T>(request: Observable<T>, apply: (result: T) => void): void {
    this.loading.set(true);
    this.loadError.set(null);
    request.subscribe({
      next: result => {
        apply(result);
        this.loading.set(false);
      },
      error: err => {
        this.loadError.set(platformBillingError(err));
        this.loading.set(false);
      }
    });
  }
}
