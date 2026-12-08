/**
 * Platform admin — usage dashboard and quota alerts (SA-07).
 *
 * KPIs and per-tenant quota consumption from Billing's persisted data (quota ledger,
 * subscriptions, manual payments). Tenant and user totals come from the directories (SA-03,
 * SA-04): when a source is not available the card says "Dato no disponible"
 * instead of showing an estimate. No revenue figures (manual payments, no invoicing).
 * The API authorizes every call with platform.usage.read; this page never decides access.
 */

import { ChangeDetectionStrategy, Component, OnInit, inject, input, signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { ButtonModule } from 'primeng/button';
import { TagModule } from 'primeng/tag';
import { platformBillingError } from '../billing/platform-billing-api.service';
import { PLATFORM_PERMISSIONS as P } from '../core/platform-permissions';
import { PlatformSessionService } from '../core/platform-session.service';
import { PlatformUsageApiService } from './platform-usage-api.service';
import {
  LIMITS,
  LIMIT_LABELS,
  NEAR_PERCENT,
  PlanLimit,
  PlatformUsageOverview,
  QuotaState,
  QuotaUsage,
  TenantUsageRow,
  UsagePage,
  barWidth,
  quotaStateLabel,
  quotaText
} from './platform-usage.models';

const PAGE_SIZE = 25;
const GUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;

@Component({
  selector: 'app-platform-usage',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DatePipe, FormsModule, RouterLink, ButtonModule, TagModule],
  template: `
    <header class="head">
      <h1>Uso de la plataforma</h1>
      <p class="muted">
        Datos persistidos de Billing: cuotas registradas por Sitios e IA, suscripciones y pagos manuales.
        Sin ingresos: los pagos son manuales y no hay facturación.
        @if (overview(); as o) { Actualizado {{ o.generatedAtUtc | date: 'short' }}. }
      </p>
    </header>

    @if (overviewError(); as e) {
      <p class="state error" role="alert">{{ e }} <button type="button" class="link" (click)="loadOverview()">Reintentar</button></p>
    } @else if (overview(); as o) {
      <section class="kpis" aria-label="Indicadores">
        <article class="kpi" data-testid="kpi-tenants">
          <span class="label">Tenants</span>
          @if (tenantTotal() === null) { <span class="na">Dato no disponible</span> } @else { <strong>{{ tenantTotal() }}</strong> }
          <span class="hint">Directorio de tenants</span>
        </article>
        <article class="kpi" data-testid="kpi-users">
          <span class="label">Usuarios</span>
          @if (userTotal() === null) { <span class="na">Dato no disponible</span> } @else { <strong>{{ userTotal() }}</strong> }
          <span class="hint">Directorio de usuarios</span>
        </article>
        <article class="kpi" data-testid="kpi-subscriptions">
          <span class="label">Con suscripción</span>
          <strong>{{ o.tenantsWithSubscription }}</strong>
          <span class="hint">El resto está en Free implícito</span>
        </article>
        <article class="kpi" data-testid="kpi-pending">
          <span class="label">Pagos pendientes</span>
          <strong>{{ o.pendingPayments }}</strong>
          @if (canBilling()) { <a class="hint" routerLink="/platform-admin/billing">Revisar en Suscripciones y pagos</a> }
        </article>
        <article class="kpi alert" data-testid="kpi-alerts">
          <span class="label">Alertas de cuota</span>
          <strong>{{ o.tenantsNearLimit + o.tenantsAtLimit + o.tenantsOverLimit }}</strong>
          <span class="hint">{{ o.tenantsNearLimit }} cerca · {{ o.tenantsAtLimit }} en el límite · {{ o.tenantsOverLimit }} excedidos</span>
        </article>
      </section>

      <section class="split">
        <div class="panel">
          <h2>Tenants por plan vigente</h2>
          <ul class="bars" data-testid="plans">
            @for (p of o.tenantsByPlan; track p.planCode) {
              <li>
                <span>{{ p.planName }}</span>
                <span class="track"><span class="fill" [style.width.%]="share(p.tenants, o.tenantsWithSubscription)"></span></span>
                <strong>{{ p.tenants }}</strong>
              </li>
            }
          </ul>
          <p class="muted small">Suscripciones vencidas o canceladas cuentan como Free.</p>
        </div>
        <div class="panel">
          <h2>Consumo total del periodo</h2>
          <table class="mini" data-testid="totals">
            <tbody>
              @for (t of o.totals; track t.limit) {
                <tr><td>{{ label(t.limit) }}</td><td class="num">{{ t.total }}</td><td class="muted small">{{ t.monthly ? 'desde ' + (o.monthStartUtc | date: 'd MMM') : 'actual' }}</td></tr>
              }
            </tbody>
          </table>
        </div>
      </section>
    } @else {
      <p class="state" role="status">Cargando indicadores…</p>
    }

    <section class="panel tenants" aria-label="Consumo por tenant">
      <h2>Consumo por tenant</h2>
      <form class="filters" (ngSubmit)="loadTenants(1)" aria-label="Filtros de consumo">
        <label>Estado mínimo
          <select name="minState" [(ngModel)]="minState" data-testid="filter-state">
            <option value="">Todos</option>
            <option value="Near">Cerca del límite o peor</option>
            <option value="AtLimit">En el límite o excedido</option>
            <option value="Over">Excedido</option>
          </select>
        </label>
        <label>Plan
          <select name="plan" [(ngModel)]="planCode">
            <option value="">Todos</option>
            @for (p of overview()?.tenantsByPlan ?? []; track p.planCode) { <option [value]="p.planCode">{{ p.planName }}</option> }
          </select>
        </label>
        <label>Cuota
          <select name="limit" [(ngModel)]="limit">
            <option value="">Todas</option>
            @for (l of limits; track l) { <option [value]="l">{{ label(l) }}</option> }
          </select>
        </label>
        <label>Tenant (ID)<input name="tenant" [(ngModel)]="tenantId" placeholder="GUID del tenant" /></label>
        <p-button type="submit" label="Buscar" icon="pi pi-search" size="small" />
      </form>

      @if (loading()) {
        <p class="state" role="status">Cargando…</p>
      } @else if (loadError(); as e) {
        <p class="state error" role="alert">{{ e }} <button type="button" class="link" (click)="loadTenants(tenants()?.page ?? 1)">Reintentar</button></p>
      } @else if (tenants(); as page) {
        @if (page.items.length === 0) {
          <p class="state" data-testid="empty">Ningún tenant cumple esos filtros. Solo aparecen tenants con consumo registrado.</p>
        } @else {
          <table class="grid" data-testid="usage-table">
            <thead><tr><th>Tenant</th><th>Plan vigente</th><th>Estado</th><th>Cuotas (peor primero)</th><th><span class="sr-only">Acciones</span></th></tr></thead>
            <tbody>
              @for (t of page.items; track t.tenantId) {
                <tr [attr.data-testid]="'tenant-' + t.tenantId">
                  <td class="mono" [title]="t.tenantId">{{ short(t.tenantId) }}</td>
                  <td>{{ t.planCode }}</td>
                  <td><p-tag [value]="state(t.worstState).label" [severity]="state(t.worstState).severity" /></td>
                  <td>
                    <ul class="quotas">
                      @for (q of t.quotas; track q.limit) {
                        <li [class]="'q ' + q.state">
                          <span class="qname">{{ label(q.limit) }}</span>
                          <span class="track" role="img" [attr.aria-label]="label(q.limit) + ': ' + quota(q)"><span class="fill" [style.width.%]="bar(q)"></span></span>
                          <span class="qval">{{ quota(q) }}</span>
                        </li>
                      }
                    </ul>
                  </td>
                  <td class="links">
                    @if (canTenants()) { <a routerLink="/platform-admin/tenants" [queryParams]="{ tenant: t.tenantId }" class="link">Tenant</a> }
                    @if (canBilling()) { <a routerLink="/platform-admin/billing" [queryParams]="{ tenant: t.tenantId }" class="link">Billing</a> }
                  </td>
                </tr>
              }
            </tbody>
          </table>
          <nav class="pager" aria-label="Paginación de consumo">
            <button type="button" [disabled]="page.page <= 1" (click)="loadTenants(page.page - 1)">Anterior</button>
            <span>Página {{ page.page }} de {{ pages(page) }} · {{ page.total }} tenants</span>
            <button type="button" [disabled]="page.page >= pages(page)" (click)="loadTenants(page.page + 1)">Siguiente</button>
          </nav>
        }
      }
      <p class="muted small">Cerca: desde {{ near }} % de la cuota. Las cuotas por sitio muestran el sitio más lleno. Excedido ocurre tras bajar de plan: el contenido se conserva pero no se puede crear más.</p>
    </section>
  `,
  styles: [`
    :host { display: block; padding: 1.5rem; max-width: 1200px; margin: 0 auto; }
    h1 { margin: 0 0 0.25rem; font-size: 1.4rem; }
    h2 { font-size: 0.95rem; margin: 0 0 0.6rem; }
    .muted { color: #64748b; margin: 0; font-size: 0.85rem; }
    .small { font-size: 0.75rem; margin-top: 0.5rem; }
    .kpis { display: grid; grid-template-columns: repeat(auto-fit, minmax(170px, 1fr)); gap: 0.75rem; margin: 1rem 0; }
    .kpi { background: #fff; border: 1px solid #e2e8f0; border-radius: 0.6rem; padding: 0.8rem 1rem; display: flex; flex-direction: column; gap: 0.2rem; }
    .kpi strong { font-size: 1.6rem; color: #0f172a; }
    .kpi.alert strong { color: #b45309; }
    .label { font-size: 0.75rem; color: #475569; text-transform: uppercase; letter-spacing: 0.03em; }
    .na { font-size: 0.9rem; color: #94a3b8; font-style: italic; padding: 0.45rem 0; }
    .hint { font-size: 0.72rem; color: #64748b; }
    a.hint { color: #4f46e5; }
    .split { display: grid; grid-template-columns: 1fr 1fr; gap: 0.75rem; }
    .panel { background: #fff; border: 1px solid #e2e8f0; border-radius: 0.6rem; padding: 1rem 1.25rem; }
    .tenants { margin-top: 0.75rem; }
    .bars { list-style: none; margin: 0; padding: 0; display: flex; flex-direction: column; gap: 0.45rem; font-size: 0.85rem; }
    .bars li { display: grid; grid-template-columns: 6rem 1fr 2.5rem; align-items: center; gap: 0.5rem; }
    .bars strong { text-align: right; }
    .track { display: inline-block; height: 0.5rem; background: #f1f5f9; border-radius: 999px; overflow: hidden; width: 100%; }
    .fill { display: block; height: 100%; background: #6366f1; border-radius: 999px; }
    .mini { width: 100%; font-size: 0.85rem; border-collapse: collapse; }
    .mini td { padding: 0.25rem 0; border-bottom: 1px solid #f1f5f9; }
    .num { text-align: right; font-weight: 600; padding-right: 0.75rem !important; }
    .filters { display: flex; flex-wrap: wrap; align-items: flex-end; gap: 0.75rem; margin-bottom: 1rem; }
    label { display: flex; flex-direction: column; gap: 0.2rem; font-size: 0.8rem; color: #475569; }
    input, select { border: 1px solid #cbd5e1; border-radius: 0.4rem; padding: 0.4rem 0.5rem; font: inherit; font-size: 0.85rem; }
    .grid { width: 100%; border-collapse: collapse; font-size: 0.85rem; }
    .grid th, .grid td { text-align: left; padding: 0.5rem; border-bottom: 1px solid #e2e8f0; vertical-align: top; }
    .grid th { background: #f8fafc; font-weight: 600; color: #334155; }
    .quotas { list-style: none; margin: 0; padding: 0; display: flex; flex-direction: column; gap: 0.3rem; min-width: 320px; }
    .q { display: grid; grid-template-columns: 10rem 1fr 6.5rem; align-items: center; gap: 0.5rem; font-size: 0.78rem; }
    .q.Near .fill { background: #f59e0b; }
    .q.AtLimit .fill, .q.Over .fill { background: #dc2626; }
    .q.Over .qval { color: #b91c1c; font-weight: 600; }
    .qval { text-align: right; font-variant-numeric: tabular-nums; }
    .mono { font-family: ui-monospace, monospace; font-size: 0.8rem; }
    .link { border: none; background: none; color: #4f46e5; cursor: pointer; padding: 0; text-decoration: underline; font: inherit; }
    .state { padding: 1.5rem; text-align: center; color: #64748b; background: #fff; border-radius: 0.5rem; }
    .error { color: #b91c1c; }
    .pager { display: flex; gap: 0.75rem; align-items: center; justify-content: flex-end; margin-top: 0.6rem; font-size: 0.8rem; }
    .pager button { border: 1px solid #cbd5e1; background: #fff; border-radius: 0.35rem; padding: 0.25rem 0.6rem; cursor: pointer; }
    .pager button:disabled { opacity: 0.5; cursor: default; }
    .sr-only { position: absolute; width: 1px; height: 1px; overflow: hidden; clip: rect(0 0 0 0); }
    .links { white-space: nowrap; }
    .links a + a { margin-left: 0.6rem; }
    @media (max-width: 860px) { .split { grid-template-columns: 1fr; } .grid { display: block; overflow-x: auto; } }
  `]
})
export class PlatformUsageComponent implements OnInit {
  private readonly api = inject(PlatformUsageApiService);
  private readonly session = inject(PlatformSessionService);

  /** ?tenant=<id> (link from the tenant directory): that tenant's quotas, whatever their state. */
  readonly tenantParam = input<string | undefined>(undefined, { alias: 'tenant' });

  readonly limits = LIMITS;
  readonly near = NEAR_PERCENT;
  readonly overview = signal<PlatformUsageOverview | null>(null);
  readonly overviewError = signal<string | null>(null);
  readonly tenantTotal = signal<number | null>(null);
  readonly userTotal = signal<number | null>(null);
  readonly tenants = signal<UsagePage<TenantUsageRow> | null>(null);
  readonly loading = signal(false);
  readonly loadError = signal<string | null>(null);

  // Filters (template-driven form state). Alerts first: the list opens on quotas near the limit.
  minState: QuotaState | '' = 'Near';
  planCode = '';
  limit: PlanLimit | '' = '';
  tenantId = '';

  ngOnInit(): void {
    const tenant = this.tenantParam()?.trim();
    if (tenant && GUID.test(tenant)) {
      this.tenantId = tenant;
      this.minState = '';
    }
    this.loadOverview();
    // Directory totals only when the operator may read them (otherwise "Dato no disponible").
    if (this.canTenants()) this.api.countTenants().subscribe(total => this.tenantTotal.set(total));
    if (this.session.has(P.usersRead)) this.api.countUsers().subscribe(total => this.userTotal.set(total));
    this.loadTenants(1);
  }

  canTenants(): boolean { return this.session.has(P.tenantsRead); }
  canBilling(): boolean { return this.session.has(P.billingRead); }

  loadOverview(): void {
    this.overviewError.set(null);
    this.api.getOverview().subscribe({
      next: result => this.overview.set(result),
      error: err => this.overviewError.set(platformBillingError(err))
    });
  }

  loadTenants(page: number): void {
    const id = this.tenantId.trim();
    if (id && !GUID.test(id)) {
      this.loadError.set('El ID de tenant debe ser un GUID. Para buscar por nombre usa el directorio de tenants.');
      return;
    }
    this.loading.set(true);
    this.loadError.set(null);
    this.api.searchTenants({
      tenantId: id || undefined,
      planCode: this.planCode || undefined,
      minState: this.minState || undefined,
      limit: this.limit || undefined,
      page,
      pageSize: PAGE_SIZE
    }).subscribe({
      next: result => {
        this.tenants.set(result);
        this.loading.set(false);
      },
      error: err => {
        this.loadError.set(platformBillingError(err));
        this.loading.set(false);
      }
    });
  }

  label(limit: PlanLimit): string { return LIMIT_LABELS[limit] ?? limit; }
  state(state: QuotaState) { return quotaStateLabel(state); }
  quota(q: QuotaUsage): string { return quotaText(q); }
  bar(q: QuotaUsage): number { return barWidth(q); }
  short(id: string): string { return `${id.slice(0, 8)}…`; }
  share(part: number, total: number): number { return total > 0 ? Math.round((part * 100) / total) : 0; }
  pages(page: UsagePage<unknown>): number { return Math.max(1, Math.ceil(page.total / page.pageSize)); }
}
