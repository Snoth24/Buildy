import { HttpErrorResponse } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { provideNoopAnimations } from '@angular/platform-browser/animations';
import { provideRouter } from '@angular/router';
import { Observable, of, throwError } from 'rxjs';
import { PLATFORM_ROLES } from '../core/platform-permissions';
import { PlatformSessionService } from '../core/platform-session.service';
import { fakePlatformSession } from '../core/testing/fake-platform-session';
import { PlatformUserDetail, PlatformUsersApiService } from './platform-users-api.service';
import { PlatformUsersComponent } from './platform-users.component';

const ID = '44444444-4444-4444-8444-444444444444';

function user(over: Partial<PlatformUserDetail> = {}): PlatformUserDetail {
  return {
    id: ID,
    displayName: 'Ana Perez',
    email: 'ana@example.com',
    emailConfirmed: true,
    status: 'Active',
    createdAt: '2026-12-01T15:04:05Z',
    lockedAt: null,
    lockedOutUntil: null,
    sessionsRevokedAt: null,
    activeSessions: 2,
    memberships: [
      { membershipId: 'm1', tenantId: 't1', tenantName: 'Veterinaria Patitas', tenantStatus: 'Active', role: 'Owner', isActive: true, createdAt: '2026-12-01T15:04:05Z' },
      { membershipId: 'm2', tenantId: 't2', tenantName: 'Panadería', tenantStatus: 'Suspended', role: 'Editor', isActive: false, createdAt: '2026-12-02T15:04:05Z' }
    ],
    ...over
  };
}

class FakeApi {
  current = user();
  detailCalls = 0;
  calls: string[] = [];
  result: Observable<PlatformUserDetail | null> | null = null;

  search() {
    return of({
      items: [{ id: ID, displayName: 'Ana Perez', maskedEmail: 'a***@example.com', emailConfirmed: true, status: 'Active' as const, createdAt: '2026-12-01T15:04:05Z', activeMemberships: 1 }],
      page: 1, pageSize: 20, totalItems: 1, totalPages: 1
    });
  }
  getUser() { this.detailCalls++; return of(this.current); }
  account(id: string, action: string, reason: string) {
    this.calls.push(`account:${action}:${reason}`);
    return this.result ?? of(action === 'access-email' ? null : user({ status: action === 'lock' ? 'Locked' : 'Active' }));
  }
  membership(id: string, membershipId: string, action: string, reason: string) {
    this.calls.push(`membership:${membershipId}:${action}:${reason}`);
    return this.result ?? of(user());
  }
}

describe('PlatformUsersComponent (SA-09 over SA-04)', () => {
  let api: FakeApi;
  let session: ReturnType<typeof fakePlatformSession>;

  beforeEach(async () => {
    api = new FakeApi();
    session = fakePlatformSession([PLATFORM_ROLES.support]);
    await TestBed.configureTestingModule({
      imports: [PlatformUsersComponent],
      providers: [provideNoopAnimations(), provideRouter([]), { provide: PlatformUsersApiService, useValue: api }, { provide: PlatformSessionService, useValue: session }]
    }).compileComponents();
  });

  function render(userId?: string) {
    const fixture = TestBed.createComponent(PlatformUsersComponent);
    if (userId) fixture.componentRef.setInput('user', userId);
    fixture.detectChanges();
    return { fixture, cmp: fixture.componentInstance, el: fixture.nativeElement as HTMLElement };
  }

  it('lists masked emails and reads the (audited) detail only when a user is opened', () => {
    const { el, cmp, fixture } = render();
    expect(el.textContent).toContain('a***@example.com');
    expect(api.detailCalls).toBe(0);
    cmp.open(ID);
    fixture.detectChanges();
    expect(api.detailCalls).toBe(1);
    expect(el.querySelector('[data-testid="user-detail"]')?.textContent).toContain('ana@example.com');
  });

  it('separates account actions (all tenants) from membership actions (one tenant)', () => {
    const { el, cmp } = render(ID);
    expect(el.querySelector('[data-testid="account-actions"]')).toBeTruthy();
    expect(el.textContent).toContain('afectan a todos sus tenants');
    expect(el.textContent).toContain('cada acción afecta solo a ese tenant');
    expect(el.querySelector('[data-testid="deactivate-m1"]')).toBeTruthy();
    expect(el.querySelector('[data-testid="activate-m2"]')).toBeTruthy();
    expect(el.textContent).toContain('tenant suspendido');

    const d = cmp.detail()!;
    cmp.askAccount(d, 'lock');
    expect(cmp.action()?.target).toContain('todos sus tenants');
    cmp.run('Fraude reportado');
    expect(cmp.detail()?.status).toBe('Locked');

    cmp.askMembership(d, d.memberships[0], 'deactivate');
    expect(cmp.action()?.target).toContain('solo ese tenant');
    expect(cmp.action()?.effect).toContain('Sus otros tenants no cambian');
    cmp.run('Dejó la empresa');
    expect(api.calls).toEqual(['account:lock:Fraude reportado', 'membership:m1:deactivate:Dejó la empresa']);
  });

  it('shows the temporary lockout apart from the platform lock', () => {
    api.current = user({ lockedOutUntil: new Date(Date.now() + 600_000).toISOString() });
    const { el } = render(ID);
    expect(el.querySelector('[data-testid="user-lock"]')?.textContent).toContain('No');
    expect(el.querySelector('[data-testid="user-lockout"]')?.textContent).toContain('Hasta');
    expect(el.querySelector('[data-testid="user-unlock-btn"]')).toBeTruthy();
    expect(el.querySelector('[data-testid="user-lock-btn"]')).toBeTruthy();
  });

  it('access email: 204 reloads the detail; 503 explains the mail service is down', () => {
    const { cmp } = render(ID);
    const before = api.detailCalls;
    cmp.askAccount(cmp.detail()!, 'access-email');
    cmp.run('Pidió acceso');
    expect(cmp.notice()?.text).toBe('Correo de acceso enviado.');
    expect(api.detailCalls).toBe(before + 1);

    api.result = throwError(() => new HttpErrorResponse({ status: 503, error: { title: 'platform.email_delivery_unavailable' } }));
    cmp.askAccount(cmp.detail()!, 'access-email');
    cmp.run('Pidió acceso');
    expect(cmp.actionError()).toContain('servicio de correo no está disponible');
  });

  it('on 409 (last owner) closes the dialog, explains and reloads', () => {
    api.result = throwError(() => new HttpErrorResponse({ status: 409, error: { title: 'platform.last_owner' } }));
    const { cmp } = render(ID);
    const before = api.detailCalls;
    const d = cmp.detail()!;
    cmp.askMembership(d, d.memberships[0], 'deactivate');
    cmp.run('Dejó la empresa');
    expect(cmp.action()).toBeNull();
    expect(cmp.notice()).toEqual({ text: 'No se puede desactivar: el tenant se quedaría sin un Owner activo.', error: true });
    expect(api.detailCalls).toBe(before + 1);
  });

  it('hides every support action without platform.users.support', () => {
    session.roles.set([]);
    const { el } = render(ID);
    expect(el.querySelector('[data-testid="user-detail"]')).toBeTruthy();
    expect(el.querySelector('[data-testid="account-actions"]')).toBeNull();
    expect(el.querySelector('[data-testid^="deactivate-"]')).toBeNull();
    expect(el.querySelector('[data-testid^="activate-"]')).toBeNull();
  });
});
