/**
 * Platform admin — tenant directory (SA-09 over the SA-03 contract).
 *
 * Search by name or exact id, status filter, sort and server paging. The list shows masked
 * owner emails; the detail (full owner emails) opens only on demand. Suspend/reactivate need
 * platform.tenants.status.write, a reason and an explicit acknowledgement; a 409 reloads the
 * detail because someone else changed it meanwhile.
 */

import { ChangeDetectionStrategy, Component, OnInit, inject, input, signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { ButtonModule } from 'primeng/button';
import { TagModule } from 'primeng/tag';
import { PLATFORM_PERMISSIONS as P } from '../core/platform-permissions';
import { PlatformSessionService } from '../core/platform-session.service';
import { isConflict, platformError } from '../core/platform-errors';
import { ReasonDialogAction, ReasonDialogComponent } from '../core/reason-dialog.component';
import {
  DirectoryPage,
  PlatformTenantDetail,
  PlatformTenantListItem,
  PlatformTenantsApiService,
  TenantSearch
} from './platform-tenants-api.service';

const PAGE_SIZE = 20;

@Component({
  selector: 'app-platform-tenants',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DatePipe, FormsModule, RouterLink, ButtonModule, TagModule, ReasonDialogComponent],
  template: `
    <header>
      <h1>Tenants</h1>
      <p class="muted">Directorio global. Las listas muestran el correo del Owner enmascarado; el detalle lo muestra completo.</p>
    </header>

    @if (notice(); as n) { <div class="notice" [class.error]="n.error" role="status" aria-live="polite" data-testid="notice">{{ n.text }}</div> }

    <form class="filters" (ngSubmit)="load(1)" aria-label="Filtros de tenants">
      <label class="grow">Buscar<input name="search" maxlength="200" [(ngModel)]="search" placeholder="Nombre o ID del tenant" data-testid="tenant-search" /></label>
      <label>Estado
        <select name="status" [(ngModel)]="status" data-testid="tenant-status-filter">
          <option value="">Todos</option><option value="active">Activos</option><option value="suspended">Suspendidos</option>
        </select>
      </label>
      <label>Orden
        <select name="sort" [(ngModel)]="sort">
          <option value="createdAt">Fecha de alta</option><option value="name">Nombre</option><option value="status">Estado</option>
        </select>
      </label>
      <label class="check"><input type="checkbox" name="desc" [(ngModel)]="descending" /> Descendente</label>
      <p-button type="submit" label="Buscar" icon="pi pi-search" size="small" />
    </form>

    @if (loading()) {
      <p class="state" role="status">Cargando…</p>
    } @else if (loadError(); as e) {
      <p class="state error" role="alert">{{ e }} <button type="button" class="link" (click)="load(page()?.page ?? 1)">Reintentar</button></p>
    } @else if (page(); as pg) {
      @if (pg.items.length === 0) {
        <p class="state" data-testid="empty">Ningún tenant coincide con la búsqueda.</p>
      } @else {
        <table class="grid" data-testid="tenants-table">
          <thead><tr><th>Nombre</th><th>Estado</th><th>Owner</th><th>Miembros activos</th><th>Alta</th></tr></thead>
          <tbody>
            @for (t of pg.items; track t.id) {
              <tr [class.sel]="detail()?.id === t.id" [attr.data-testid]="'tenant-' + t.id">
                <td><button type="button" class="link" (click)="open(t.id)">{{ t.name }}</button></td>
                <td><p-tag [value]="statusLabel(t.status)" [severity]="t.status === 'Active' ? 'success' : 'danger'" /></td>
                <td>{{ t.maskedOwnerEmail ?? '—' }}</td>
                <td>{{ t.activeMembers }}</td>
                <td>{{ t.createdAt | date: 'mediumDate' }}</td>
              </tr>
            }
          </tbody>
        </table>
        <nav class="pager" aria-label="Paginación de tenants">
          <button type="button" [disabled]="pg.page <= 1" (click)="load(pg.page - 1)">Anterior</button>
          <span>Página {{ pg.page }} de {{ pg.totalPages || 1 }} · {{ pg.totalItems }} tenants</span>
          <button type="button" [disabled]="pg.page >= pg.totalPages" (click)="load(pg.page + 1)">Siguiente</button>
        </nav>
      }
    }

    @if (detailError(); as e) { <p class="state error" role="alert" data-testid="detail-error">{{ e }}</p> }
    @if (detail(); as d) {
      <section class="detail" aria-label="Detalle del tenant" data-testid="tenant-detail">
        <header>
          <h2>{{ d.name }} <p-tag [value]="statusLabel(d.status)" [severity]="d.status === 'Active' ? 'success' : 'danger'" /></h2>
          <button type="button" class="link" (click)="detail.set(null)">Cerrar</button>
        </header>
        <dl>
          <dt>ID</dt><dd class="mono">{{ d.id }}</dd>
          <dt>Alta</dt><dd>{{ d.createdAt | date: 'medium' }}</dd>
          @if (d.statusChangedAt) {
            <dt>Último cambio de estado</dt><dd>{{ d.statusChangedAt | date: 'medium' }} — {{ d.statusReason ?? 'sin motivo' }}</dd>
          }
          <dt>Owners</dt>
          <dd>
            @for (o of d.owners; track o.userId) { <div>{{ o.displayName }} · {{ o.email }}</div> } @empty { <span class="muted">Sin Owner activo</span> }
          </dd>
          <dt>Miembros</dt><dd>{{ d.activeMembers }} activos · {{ d.inactiveMembers }} inactivos</dd>
          <dt>Suscripción</dt>
          <dd data-testid="tenant-subscription">
            @if (!d.subscriptionAvailable) {
              <span class="muted">Dato no disponible</span>
            } @else if (d.subscription; as s) {
              {{ s.planName }} · {{ s.status }} · hasta {{ s.currentPeriodEndUtc | date: 'mediumDate' }}
            } @else {
              Free (sin suscripción)
            }
          </dd>
        </dl>
        <div class="actions">
          @if (canBilling()) { <a [routerLink]="['/platform-admin/billing']" [queryParams]="{ tenant: d.id }" class="link">Ver billing</a> }
          @if (canUsage()) { <a [routerLink]="['/platform-admin/usage']" [queryParams]="{ tenant: d.id }" class="link">Ver consumo</a> }
          @if (canChangeStatus()) {
            @if (d.status === 'Active') {
              <p-button label="Suspender" severity="danger" size="small" [outlined]="true" (onClick)="askSuspend(d)" data-testid="tenant-suspend" />
            } @else {
              <p-button label="Reactivar" severity="success" size="small" (onClick)="askReactivate(d)" data-testid="tenant-reactivate" />
            }
          }
        </div>
      </section>
    }

    <app-reason-dialog [action]="action()" [busy]="busy()" [error]="actionError()" (confirmed)="run($event)" (cancelled)="closeAction()" />
  `,
  styles: [`
    :host { display: block; padding: 1.5rem; max-width: 1200px; margin: 0 auto; }
    h1 { margin: 0 0 0.25rem; font-size: 1.4rem; }
    .muted { color: #64748b; margin: 0; font-size: 0.85rem; }
    .filters { display: flex; flex-wrap: wrap; align-items: flex-end; gap: 0.75rem; margin: 1rem 0; }
    .grow { flex: 1; min-width: 220px; }
    label { display: flex; flex-direction: column; gap: 0.2rem; font-size: 0.8rem; color: #475569; }
    label.check { flex-direction: row; align-items: center; gap: 0.4rem; }
    input:not([type=checkbox]), select { border: 1px solid #cbd5e1; border-radius: 0.4rem; padding: 0.4rem 0.5rem; font: inherit; font-size: 0.85rem; }
    .grid { width: 100%; border-collapse: collapse; font-size: 0.85rem; background: #fff; }
    .grid th, .grid td { text-align: left; padding: 0.5rem; border-bottom: 1px solid #e2e8f0; }
    .grid th { background: #f8fafc; font-weight: 600; color: #334155; }
    tr.sel { background: #eef2ff; }
    .link { border: none; background: none; color: #4f46e5; cursor: pointer; padding: 0; text-decoration: underline; font: inherit; }
    .mono { font-family: ui-monospace, monospace; font-size: 0.8rem; }
    .state { padding: 1.5rem; text-align: center; color: #64748b; background: #fff; border-radius: 0.5rem; }
    .error { color: #b91c1c; }
    .notice { padding: 0.6rem 0.8rem; border-radius: 0.45rem; background: #ecfdf5; color: #065f46; margin: 0.75rem 0; font-size: 0.85rem; }
    .notice.error { background: #fef2f2; color: #991b1b; }
    .pager { display: flex; gap: 0.75rem; align-items: center; justify-content: flex-end; margin-top: 0.6rem; font-size: 0.8rem; }
    .pager button { border: 1px solid #cbd5e1; background: #fff; border-radius: 0.35rem; padding: 0.25rem 0.6rem; cursor: pointer; }
    .pager button:disabled { opacity: 0.5; cursor: default; }
    .detail { margin-top: 1.5rem; background: #fff; border: 1px solid #e2e8f0; border-radius: 0.6rem; padding: 1rem 1.25rem; }
    .detail header { display: flex; justify-content: space-between; align-items: center; }
    .detail h2 { font-size: 1rem; margin: 0; display: flex; gap: 0.5rem; align-items: center; }
    dl { display: grid; grid-template-columns: max-content 1fr; gap: 0.35rem 1rem; font-size: 0.85rem; }
    dt { color: #64748b; }
    dd { margin: 0; }
    .actions { display: flex; flex-wrap: wrap; gap: 0.9rem; align-items: center; margin-top: 0.75rem; }
    @media (max-width: 760px) { .grid { display: block; overflow-x: auto; } }
  `]
})
export class PlatformTenantsComponent implements OnInit {
  private readonly api = inject(PlatformTenantsApiService);
  private readonly session = inject(PlatformSessionService);

  /** ?tenant=<id> opens that tenant's detail (links from other sections). */
  readonly tenantParam = input<string | undefined>(undefined, { alias: 'tenant' });

  readonly page = signal<DirectoryPage<PlatformTenantListItem> | null>(null);
  readonly loading = signal(false);
  readonly loadError = signal<string | null>(null);
  readonly detail = signal<PlatformTenantDetail | null>(null);
  readonly detailError = signal<string | null>(null);
  readonly notice = signal<{ text: string; error: boolean } | null>(null);

  readonly action = signal<(ReasonDialogAction & { kind: 'suspend' | 'reactivate'; tenantId: string }) | null>(null);
  readonly busy = signal(false);
  readonly actionError = signal<string | null>(null);

  search = '';
  status: '' | 'active' | 'suspended' = '';
  sort: NonNullable<TenantSearch['sort']> = 'createdAt';
  descending = true;

  canChangeStatus(): boolean { return this.session.has(P.tenantsStatusWrite); }
  canBilling(): boolean { return this.session.has(P.billingRead); }
  canUsage(): boolean { return this.session.has(P.usageRead); }

  ngOnInit(): void {
    this.load(1);
    const id = this.tenantParam()?.trim();
    if (id) this.open(id);
  }

  load(page: number): void {
    this.loading.set(true);
    this.loadError.set(null);
    this.api.search({
      search: this.search.trim() || undefined,
      status: this.status || undefined,
      sort: this.sort,
      descending: this.descending,
      page,
      pageSize: PAGE_SIZE
    }).subscribe({
      next: result => { this.page.set(result); this.loading.set(false); },
      error: err => { this.loadError.set(platformError(err)); this.loading.set(false); }
    });
  }

  open(id: string): void {
    this.detailError.set(null);
    this.api.getTenant(id).subscribe({
      next: detail => this.detail.set(detail),
      error: err => { this.detail.set(null); this.detailError.set(platformError(err)); }
    });
  }

  askSuspend(d: PlatformTenantDetail): void {
    this.openAction({
      kind: 'suspend',
      tenantId: d.id,
      title: 'Suspender tenant',
      target: `Tenant ${d.name}`,
      danger: true,
      effect: 'Sus usuarios no podrán iniciar sesión en este tenant y las sesiones abiertas dejarán de funcionar. Los datos se conservan; se puede reactivar.'
    });
  }

  askReactivate(d: PlatformTenantDetail): void {
    this.openAction({
      kind: 'reactivate',
      tenantId: d.id,
      title: 'Reactivar tenant',
      target: `Tenant ${d.name}`,
      effect: 'Sus usuarios podrán volver a iniciar sesión en este tenant.'
    });
  }

  run(reason: string): void {
    const a = this.action();
    if (!a) return;
    this.busy.set(true);
    this.actionError.set(null);
    const call = a.kind === 'suspend' ? this.api.suspend(a.tenantId, reason) : this.api.reactivate(a.tenantId, reason);
    call.subscribe({
      next: detail => {
        this.busy.set(false);
        this.action.set(null);
        this.detail.set(detail);
        this.notice.set({ text: a.kind === 'suspend' ? `Tenant ${detail.name} suspendido.` : `Tenant ${detail.name} reactivado.`, error: false });
        this.load(this.page()?.page ?? 1);
      },
      error: err => {
        this.busy.set(false);
        if (isConflict(err)) {
          // The state changed meanwhile: close, reload and say why.
          this.action.set(null);
          this.notice.set({ text: platformError(err), error: true });
          this.open(a.tenantId);
          this.load(this.page()?.page ?? 1);
        } else {
          this.actionError.set(platformError(err));
        }
      }
    });
  }

  closeAction(): void {
    if (!this.busy()) this.action.set(null);
  }

  statusLabel(status: string): string {
    return status === 'Active' ? 'Activo' : status === 'Suspended' ? 'Suspendido' : status;
  }

  private openAction(action: ReasonDialogAction & { kind: 'suspend' | 'reactivate'; tenantId: string }): void {
    this.notice.set(null);
    this.actionError.set(null);
    this.action.set(action);
  }
}
