/**
 * Platform admin — global audit (SA-09 over Agent A's SA-08 routes).
 *
 * Read-only, append-only log of administrative actions. Three scopes, each with its own
 * permission: all (platform.audit.read), support (…read.support) and billing (…read.billing);
 * only the scopes the operator holds are offered. The API audits each read of the log itself.
 */

import { ChangeDetectionStrategy, Component, Injectable, OnInit, computed, inject, signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { HttpParams } from '@angular/common/http';
import { RouterLink } from '@angular/router';
import { Observable } from 'rxjs';
import { TagModule } from 'primeng/tag';
import { ApiClient } from '../../../core/http/api-client';
import { PLATFORM_PERMISSIONS as P, PlatformPermission } from '../core/platform-permissions';
import { PlatformSessionService } from '../core/platform-session.service';
import { platformError } from '../core/platform-errors';

export interface PlatformAuditRecord {
  id: string;
  actorUserId: string;
  permission: string;
  action: string;
  resourceType: string;
  resourceId: string | null;
  targetTenantId: string | null;
  targetUserId: string | null;
  category: string;
  outcome: string;
  reason: string | null;
  occurredAtUtc: string;
  correlationId: string;
}

export interface PlatformAuditPage {
  items: PlatformAuditRecord[];
  page: number;
  pageSize: number;
  totalCount: number;
}

export type AuditScope = 'all' | 'support' | 'billing';

export const AUDIT_SCOPES: readonly { scope: AuditScope; label: string; path: string; permission: PlatformPermission }[] = [
  { scope: 'all', label: 'Toda la plataforma', path: '', permission: P.auditRead },
  { scope: 'support', label: 'Soporte', path: '/support', permission: P.auditReadSupport },
  { scope: 'billing', label: 'Facturación', path: '/billing', permission: P.auditReadBilling }
];

@Injectable({ providedIn: 'root' })
export class PlatformAuditApiService extends ApiClient {
  page(scope: AuditScope, page: number, pageSize: number): Observable<PlatformAuditPage> {
    const path = AUDIT_SCOPES.find(item => item.scope === scope)!.path;
    return this.get(`/platform/audit${path}`, new HttpParams().set('page', page).set('pageSize', pageSize));
  }
}

const PAGE_SIZE = 50;

@Component({
  selector: 'app-platform-audit',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DatePipe, RouterLink, TagModule],
  template: `
    <header>
      <h1>Auditoría</h1>
      <p class="muted">Registro de solo lectura de las acciones administrativas, la más reciente primero. Consultarlo también queda registrado.</p>
    </header>

    @if (scopes().length > 1) {
      <div class="tabs" role="tablist" aria-label="Alcance">
        @for (s of scopes(); track s.scope) {
          <button type="button" role="tab" [attr.aria-selected]="scope() === s.scope" [class.on]="scope() === s.scope" (click)="setScope(s.scope)" [attr.data-testid]="'scope-' + s.scope">{{ s.label }}</button>
        }
      </div>
    }

    @if (loading()) {
      <p class="state" role="status">Cargando…</p>
    } @else if (error(); as e) {
      <p class="state error" role="alert">{{ e }} <button type="button" class="link" (click)="load(result()?.page ?? 1)">Reintentar</button></p>
    } @else if (result(); as r) {
      @if (r.items.length === 0) {
        <p class="state" data-testid="empty">Sin registros en este alcance.</p>
      } @else {
        <table class="grid" data-testid="audit-table">
          <thead><tr><th>Fecha</th><th>Acción</th><th>Resultado</th><th>Operador</th><th>Objetivo</th><th>Motivo</th><th>Correlación</th></tr></thead>
          <tbody>
            @for (a of r.items; track a.id) {
              <tr>
                <td>{{ a.occurredAtUtc | date: 'short' }}</td>
                <td><div class="mono">{{ a.action }}</div><div class="sub">{{ a.category }} · {{ a.permission }}</div></td>
                <td><p-tag [value]="a.outcome === 'Succeeded' ? 'Correcto' : a.outcome === 'Failed' ? 'Fallido' : a.outcome" [severity]="a.outcome === 'Succeeded' ? 'success' : a.outcome === 'Failed' ? 'danger' : 'secondary'" /></td>
                <td class="mono" [title]="a.actorUserId">{{ short(a.actorUserId) }}</td>
                <td>
                  @if (a.targetTenantId) {
                    @if (canTenants()) { <a class="link mono" [routerLink]="['/platform-admin/tenants']" [queryParams]="{ tenant: a.targetTenantId }">tenant {{ short(a.targetTenantId) }}</a> }
                    @else { <span class="mono">tenant {{ short(a.targetTenantId) }}</span> }
                  }
                  @if (a.targetUserId) {
                    @if (canUsers()) { <a class="link mono" [routerLink]="['/platform-admin/users']" [queryParams]="{ user: a.targetUserId }">usuario {{ short(a.targetUserId) }}</a> }
                    @else { <span class="mono">usuario {{ short(a.targetUserId) }}</span> }
                  }
                  @if (!a.targetTenantId && !a.targetUserId) { <span class="sub">{{ a.resourceType }}</span> }
                </td>
                <td class="reason">{{ a.reason ?? '—' }}</td>
                <td class="mono sub" [title]="a.correlationId">{{ short(a.correlationId) }}</td>
              </tr>
            }
          </tbody>
        </table>
        <nav class="pager" aria-label="Paginación de auditoría">
          <button type="button" [disabled]="r.page <= 1" (click)="load(r.page - 1)">Anterior</button>
          <span>Página {{ r.page }} de {{ pages(r) }} · {{ r.totalCount }} registros</span>
          <button type="button" [disabled]="r.page >= pages(r)" (click)="load(r.page + 1)">Siguiente</button>
        </nav>
      }
    }
  `,
  styles: [`
    :host { display: block; padding: 1.5rem; max-width: 1280px; margin: 0 auto; }
    h1 { margin: 0 0 0.25rem; font-size: 1.4rem; }
    .muted { color: #64748b; margin: 0; font-size: 0.85rem; }
    .tabs { display: flex; gap: 0.25rem; margin: 1rem 0; border-bottom: 1px solid #e2e8f0; }
    .tabs button { border: none; background: none; padding: 0.55rem 0.9rem; cursor: pointer; font: inherit; color: #475569; border-bottom: 2px solid transparent; }
    .tabs button.on { color: #4f46e5; border-bottom-color: #4f46e5; font-weight: 600; }
    .grid { width: 100%; border-collapse: collapse; font-size: 0.82rem; background: #fff; margin-top: 1rem; }
    .grid th, .grid td { text-align: left; padding: 0.45rem 0.5rem; border-bottom: 1px solid #e2e8f0; vertical-align: top; }
    .grid th { background: #f8fafc; font-weight: 600; color: #334155; }
    .grid td > a, .grid td > span { display: block; }
    .mono { font-family: ui-monospace, monospace; font-size: 0.78rem; }
    .sub { color: #64748b; font-size: 0.72rem; }
    .reason { max-width: 260px; overflow-wrap: anywhere; }
    .link { color: #4f46e5; text-decoration: underline; border: none; background: none; cursor: pointer; padding: 0; font: inherit; }
    .state { padding: 1.5rem; text-align: center; color: #64748b; background: #fff; border-radius: 0.5rem; margin-top: 1rem; }
    .error { color: #b91c1c; }
    .pager { display: flex; gap: 0.75rem; align-items: center; justify-content: flex-end; margin-top: 0.6rem; font-size: 0.8rem; }
    .pager button { border: 1px solid #cbd5e1; background: #fff; border-radius: 0.35rem; padding: 0.25rem 0.6rem; cursor: pointer; }
    .pager button:disabled { opacity: 0.5; cursor: default; }
    @media (max-width: 900px) { .grid { display: block; overflow-x: auto; } }
  `]
})
export class PlatformAuditComponent implements OnInit {
  private readonly api = inject(PlatformAuditApiService);
  private readonly session = inject(PlatformSessionService);

  readonly scopes = computed(() => {
    this.session.permissions();
    return AUDIT_SCOPES.filter(item => this.session.has(item.permission));
  });
  readonly scope = signal<AuditScope>('all');
  readonly result = signal<PlatformAuditPage | null>(null);
  readonly loading = signal(false);
  readonly error = signal<string | null>(null);

  canTenants(): boolean { return this.session.has(P.tenantsRead); }
  canUsers(): boolean { return this.session.has(P.usersRead); }

  ngOnInit(): void {
    const first = this.scopes()[0];
    if (first) this.setScope(first.scope);
  }

  setScope(scope: AuditScope): void {
    this.scope.set(scope);
    this.load(1);
  }

  load(page: number): void {
    this.loading.set(true);
    this.error.set(null);
    this.api.page(this.scope(), page, PAGE_SIZE).subscribe({
      next: result => { this.result.set(result); this.loading.set(false); },
      error: err => { this.error.set(platformError(err)); this.loading.set(false); }
    });
  }

  short(id: string): string { return id.length > 8 ? `${id.slice(0, 8)}…` : id; }
  pages(r: PlatformAuditPage): number { return Math.max(1, Math.ceil(r.totalCount / Math.max(1, r.pageSize))); }
}
