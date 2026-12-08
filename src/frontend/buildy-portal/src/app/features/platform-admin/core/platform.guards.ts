/**
 * Route guards of /platform-admin. They only shape navigation: the API authorizes every call.
 */

import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { PlatformPermission, PLATFORM_PERMISSIONS as P } from './platform-permissions';
import { PlatformSessionService } from './platform-session.service';

/** Sections of the panel in menu order, with the permissions that make each one visible. */
export interface PlatformSection {
  path: string;
  label: string;
  icon: string;
  anyOf: readonly PlatformPermission[];
}

export const PLATFORM_SECTIONS: readonly PlatformSection[] = [
  { path: 'usage', label: 'Resumen y uso', icon: 'pi pi-chart-bar', anyOf: [P.usageRead] },
  { path: 'tenants', label: 'Tenants', icon: 'pi pi-building', anyOf: [P.tenantsRead] },
  { path: 'users', label: 'Usuarios', icon: 'pi pi-users', anyOf: [P.usersRead] },
  { path: 'billing', label: 'Suscripciones y pagos', icon: 'pi pi-credit-card', anyOf: [P.billingRead] },
  { path: 'audit', label: 'Auditoría', icon: 'pi pi-history', anyOf: [P.auditRead, P.auditReadSupport, P.auditReadBilling] }
];

/** Requires a platform session; otherwise goes to the platform login (never the tenant one). */
export const platformSessionGuard: CanActivateFn = (_route, state) => {
  const session = inject(PlatformSessionService);
  if (session.token()) return true;
  return inject(Router).createUrlTree(['/platform-admin/login'], { queryParams: { returnUrl: state.url } });
};

/** Only for the login page: an operator already signed in goes to the first section. */
export const platformGuestGuard: CanActivateFn = () => {
  const session = inject(PlatformSessionService);
  return session.token() ? inject(Router).createUrlTree(['/platform-admin']) : true;
};

/** Section visible to the operator's roles; otherwise the first allowed section (or "no access"). */
export function platformSectionGuard(anyOf: readonly PlatformPermission[]): CanActivateFn {
  return () => {
    const session = inject(PlatformSessionService);
    if (session.hasAny(anyOf)) return true;
    return inject(Router).createUrlTree(['/platform-admin', firstSection(session) ?? 'no-access']);
  };
}

/** Landing: the first section the operator can open. */
export const platformLandingGuard: CanActivateFn = () => {
  const session = inject(PlatformSessionService);
  return inject(Router).createUrlTree(['/platform-admin', firstSection(session) ?? 'no-access']);
};

export function firstSection(session: PlatformSessionService): string | null {
  return PLATFORM_SECTIONS.find(section => session.hasAny(section.anyOf))?.path ?? null;
}
