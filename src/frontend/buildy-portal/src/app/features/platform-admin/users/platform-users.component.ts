/**
 * Platform admin — users and memberships (SA-09 over the SA-04 contract).
 *
 * The list shows masked emails. The detail shows the full email and its every read is audited,
 * so it opens only when the operator clicks a user. Actions are split in two groups:
 * - account (lock, unlock, revoke sessions, access email): affect every tenant of the person;
 * - membership (activate/deactivate): affect only that tenant.
 * All need platform.users.support, a reason and an acknowledgement. A 409 reloads the detail.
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
import { DirectoryPage } from '../tenants/platform-tenants-api.service';
import {
  AccountAction,
  MembershipAction,
  PlatformMembership,
  PlatformUserDetail,
  PlatformUserListItem,
  PlatformUsersApiService,
  UserSearch
} from './platform-users-api.service';

const PAGE_SIZE = 20;

type PendingAction = ReasonDialogAction &
  ({ scope: 'account'; userId: string; kind: AccountAction } | { scope: 'membership'; userId: string; membershipId: string; kind: MembershipAction });

const ACCOUNT_ACTIONS: Record<AccountAction, { title: string; effect: string; done: string; danger?: boolean }> = {
  lock: {
    title: 'Bloquear cuenta',
    effect: 'La persona no podrá iniciar sesión en ningún tenant y todas sus sesiones terminan ahora.',
    done: 'Cuenta bloqueada.',
    danger: true
  },
  unlock: {
    title: 'Desbloquear cuenta',
    effect: 'Quita el bloqueo de la plataforma y el temporal por contraseñas fallidas.',
    done: 'Cuenta desbloqueada.'
  },
  'sessions/revoke': {
    title: 'Revocar sesiones',
    effect: 'Termina todas sus sesiones en todos los tenants. Podrá volver a entrar con su contraseña.',
    done: 'Sesiones revocadas.',
    danger: true
  },
  'access-email': {
    title: 'Enviar correo de acceso',
    effect: 'Envía el correo de recuperación de contraseña a la dirección de la cuenta.',
    done: 'Correo de acceso enviado.'
  }
};

@Component({
  selector: 'app-platform-users',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DatePipe, FormsModule, RouterLink, ButtonModule, TagModule, ReasonDialogComponent],
  template: `
    <header>
      <h1>Usuarios</h1>
      <p class="muted">Directorio global de cuentas. Las listas muestran el correo enmascarado; abrir un usuario muestra el correo completo y queda auditado.</p>
    </header>

    @if (notice(); as n) { <div class="notice" [class.error]="n.error" role="status" aria-live="polite" data-testid="notice">{{ n.text }}</div> }

    <form class="filters" (ngSubmit)="load(1)" aria-label="Filtros de usuarios">
      <label class="grow">Buscar<input name="search" maxlength="200" [(ngModel)]="search" placeholder="Correo, nombre o ID" data-testid="user-search" /></label>
      <label>Estado
        <select name="status" [(ngModel)]="status">
          <option value="">Todos</option><option value="active">Activos</option><option value="locked">Bloqueados</option>
        </select>
      </label>
      <label>Orden
        <select name="sort" [(ngModel)]="sort">
          <option value="createdAt">Fecha de alta</option><option value="displayName">Nombre</option><option value="email">Correo</option>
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
        <p class="state" data-testid="empty">Ningún usuario coincide con la búsqueda.</p>
      } @else {
        <table class="grid" data-testid="users-table">
          <thead><tr><th>Nombre</th><th>Correo</th><th>Estado</th><th>Membresías activas</th><th>Alta</th></tr></thead>
          <tbody>
            @for (u of pg.items; track u.id) {
              <tr [class.sel]="detail()?.id === u.id" [attr.data-testid]="'user-' + u.id">
                <td><button type="button" class="link" (click)="open(u.id)">{{ u.displayName }}</button></td>
                <td>{{ u.maskedEmail }}@if (!u.emailConfirmed) { <span class="muted"> · sin confirmar</span> }</td>
                <td><p-tag [value]="statusLabel(u.status)" [severity]="u.status === 'Active' ? 'success' : 'danger'" /></td>
                <td>{{ u.activeMemberships }}</td>
                <td>{{ u.createdAt | date: 'mediumDate' }}</td>
              </tr>
            }
          </tbody>
        </table>
        <nav class="pager" aria-label="Paginación de usuarios">
          <button type="button" [disabled]="pg.page <= 1" (click)="load(pg.page - 1)">Anterior</button>
          <span>Página {{ pg.page }} de {{ pg.totalPages || 1 }} · {{ pg.totalItems }} usuarios</span>
          <button type="button" [disabled]="pg.page >= pg.totalPages" (click)="load(pg.page + 1)">Siguiente</button>
        </nav>
      }
    }

    @if (detailError(); as e) { <p class="state error" role="alert" data-testid="detail-error">{{ e }}</p> }
    @if (detail(); as d) {
      <section class="detail" aria-label="Detalle del usuario" data-testid="user-detail">
        <header>
          <h2>{{ d.displayName }} <p-tag [value]="statusLabel(d.status)" [severity]="d.status === 'Active' ? 'success' : 'danger'" /></h2>
          <button type="button" class="link" (click)="detail.set(null)">Cerrar</button>
        </header>
        <dl>
          <dt>Correo</dt><dd>{{ d.email }} {{ d.emailConfirmed ? '' : '(sin confirmar)' }}</dd>
          <dt>ID</dt><dd class="mono">{{ d.id }}</dd>
          <dt>Alta</dt><dd>{{ d.createdAt | date: 'medium' }}</dd>
          <dt>Bloqueo de la plataforma</dt>
          <dd data-testid="user-lock">{{ d.status === 'Locked' ? 'Bloqueada desde ' + (d.lockedAt | date: 'medium') : 'No' }}</dd>
          <dt>Bloqueo temporal por contraseñas</dt>
          <dd data-testid="user-lockout">{{ lockoutActive(d) ? 'Hasta ' + (d.lockedOutUntil | date: 'medium') : 'No' }}</dd>
          <dt>Sesiones activas</dt>
          <dd>{{ d.activeSessions }}@if (d.sessionsRevokedAt) { <span class="muted"> · revocadas por última vez {{ d.sessionsRevokedAt | date: 'medium' }}</span> }</dd>
        </dl>

        @if (canSupport()) {
          <h3>Acciones de cuenta <span class="scope">afectan a todos sus tenants</span></h3>
          <div class="actions" data-testid="account-actions">
            @if (d.status === 'Active') {
              <p-button label="Bloquear cuenta" severity="danger" size="small" [outlined]="true" (onClick)="askAccount(d, 'lock')" data-testid="user-lock-btn" />
            }
            @if (d.status === 'Locked' || lockoutActive(d)) {
              <p-button label="Desbloquear" severity="success" size="small" (onClick)="askAccount(d, 'unlock')" data-testid="user-unlock-btn" />
            }
            <p-button label="Revocar sesiones" size="small" [outlined]="true" (onClick)="askAccount(d, 'sessions/revoke')" [disabled]="d.activeSessions === 0" data-testid="user-revoke-btn" />
            <p-button label="Enviar correo de acceso" size="small" [outlined]="true" (onClick)="askAccount(d, 'access-email')" [disabled]="d.status === 'Locked'" data-testid="user-email-btn" />
          </div>
        }

        <h3>Membresías <span class="scope">cada acción afecta solo a ese tenant</span></h3>
        <table class="grid" data-testid="memberships">
          <thead><tr><th>Tenant</th><th>Rol</th><th>Membresía</th><th>Desde</th><th><span class="sr-only">Acciones</span></th></tr></thead>
          <tbody>
            @for (m of d.memberships; track m.membershipId) {
              <tr [attr.data-testid]="'membership-' + m.membershipId">
                <td>
                  @if (canTenants()) { <a [routerLink]="['/platform-admin/tenants']" [queryParams]="{ tenant: m.tenantId }" class="link">{{ m.tenantName }}</a> } @else { {{ m.tenantName }} }
                  @if (m.tenantStatus !== 'Active') { <span class="warn"> · tenant suspendido</span> }
                </td>
                <td>{{ m.role }}</td>
                <td><p-tag [value]="m.isActive ? 'Activa' : 'Inactiva'" [severity]="m.isActive ? 'success' : 'secondary'" /></td>
                <td>{{ m.createdAt | date: 'mediumDate' }}</td>
                <td>
                  @if (canSupport()) {
                    @if (m.isActive) {
                      <p-button label="Desactivar" size="small" severity="danger" [text]="true" (onClick)="askMembership(d, m, 'deactivate')" [attr.data-testid]="'deactivate-' + m.membershipId" />
                    } @else {
                      <p-button label="Activar" size="small" [text]="true" (onClick)="askMembership(d, m, 'activate')" [attr.data-testid]="'activate-' + m.membershipId" />
                    }
                  }
                </td>
              </tr>
            } @empty {
              <tr><td colspan="5" class="muted">Sin membresías.</td></tr>
            }
          </tbody>
        </table>
      </section>
    }

    <app-reason-dialog [action]="action()" [busy]="busy()" [error]="actionError()" (confirmed)="run($event)" (cancelled)="closeAction()" />
  `,
  styles: [`
    :host { display: block; padding: 1.5rem; max-width: 1200px; margin: 0 auto; }
    h1 { margin: 0 0 0.25rem; font-size: 1.4rem; }
    h3 { font-size: 0.9rem; margin: 1.2rem 0 0.5rem; }
    .scope { font-weight: 400; color: #b45309; font-size: 0.75rem; margin-left: 0.4rem; }
    .muted { color: #64748b; margin: 0; font-size: 0.85rem; }
    .warn { color: #b45309; font-size: 0.8rem; }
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
    .actions { display: flex; flex-wrap: wrap; gap: 0.5rem; }
    .sr-only { position: absolute; width: 1px; height: 1px; overflow: hidden; clip: rect(0 0 0 0); }
    @media (max-width: 760px) { .grid { display: block; overflow-x: auto; } }
  `]
})
export class PlatformUsersComponent implements OnInit {
  private readonly api = inject(PlatformUsersApiService);
  private readonly session = inject(PlatformSessionService);

  /** ?user=<id> opens that user's detail (an audited read). */
  readonly userParam = input<string | undefined>(undefined, { alias: 'user' });

  readonly page = signal<DirectoryPage<PlatformUserListItem> | null>(null);
  readonly loading = signal(false);
  readonly loadError = signal<string | null>(null);
  readonly detail = signal<PlatformUserDetail | null>(null);
  readonly detailError = signal<string | null>(null);
  readonly notice = signal<{ text: string; error: boolean } | null>(null);

  readonly action = signal<PendingAction | null>(null);
  readonly busy = signal(false);
  readonly actionError = signal<string | null>(null);

  search = '';
  status: '' | 'active' | 'locked' = '';
  sort: NonNullable<UserSearch['sort']> = 'createdAt';
  descending = true;

  canSupport(): boolean { return this.session.has(P.usersSupport); }
  canTenants(): boolean { return this.session.has(P.tenantsRead); }

  ngOnInit(): void {
    this.load(1);
    const id = this.userParam()?.trim();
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
    this.api.getUser(id).subscribe({
      next: detail => this.detail.set(detail),
      error: err => { this.detail.set(null); this.detailError.set(platformError(err)); }
    });
  }

  askAccount(d: PlatformUserDetail, kind: AccountAction): void {
    const meta = ACCOUNT_ACTIONS[kind];
    this.openAction({
      scope: 'account',
      userId: d.id,
      kind,
      title: meta.title,
      effect: meta.effect,
      danger: meta.danger,
      target: `Cuenta de ${d.displayName} (${d.email}) · todos sus tenants`
    });
  }

  askMembership(d: PlatformUserDetail, m: PlatformMembership, kind: MembershipAction): void {
    this.openAction({
      scope: 'membership',
      userId: d.id,
      membershipId: m.membershipId,
      kind,
      title: kind === 'deactivate' ? 'Desactivar membresía' : 'Activar membresía',
      effect: kind === 'deactivate'
        ? `${d.displayName} pierde el acceso a ${m.tenantName} y sus sesiones en ese tenant terminan. Sus otros tenants no cambian.`
        : `${d.displayName} recupera el acceso a ${m.tenantName} con el rol ${m.role}.`,
      danger: kind === 'deactivate',
      target: `Membresía de ${d.displayName} en ${m.tenantName} · solo ese tenant`
    });
  }

  run(reason: string): void {
    const a = this.action();
    if (!a) return;
    this.busy.set(true);
    this.actionError.set(null);
    const call = a.scope === 'account'
      ? this.api.account(a.userId, a.kind, reason)
      : this.api.membership(a.userId, a.membershipId, a.kind, reason);

    call.subscribe({
      next: detail => {
        this.busy.set(false);
        this.action.set(null);
        this.notice.set({
          text: a.scope === 'account' ? ACCOUNT_ACTIONS[a.kind].done : a.kind === 'deactivate' ? 'Membresía desactivada.' : 'Membresía activada.',
          error: false
        });
        if (detail) this.detail.set(detail);
        else this.open(a.userId);
        this.load(this.page()?.page ?? 1);
      },
      error: err => {
        this.busy.set(false);
        if (isConflict(err)) {
          this.action.set(null);
          this.notice.set({ text: platformError(err), error: true });
          this.open(a.userId);
        } else {
          this.actionError.set(platformError(err));
        }
      }
    });
  }

  closeAction(): void {
    if (!this.busy()) this.action.set(null);
  }

  lockoutActive(d: PlatformUserDetail): boolean {
    return !!d.lockedOutUntil && Date.parse(d.lockedOutUntil) > Date.now();
  }

  statusLabel(status: string): string {
    return status === 'Active' ? 'Activa' : status === 'Locked' ? 'Bloqueada' : status;
  }

  private openAction(action: PendingAction): void {
    this.notice.set(null);
    this.actionError.set(null);
    this.action.set(action);
  }
}
