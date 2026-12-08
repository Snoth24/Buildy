import { computed, signal } from '@angular/core';
import { PlatformPermission, PLATFORM_ROLES, permissionsFor } from '../platform-permissions';
import { PlatformSessionService } from '../platform-session.service';

/** Test double of the platform session with the given roles (default: superadmin). */
export function fakePlatformSession(roles: string[] = [PLATFORM_ROLES.superAdmin]) {
  const current = signal(roles);
  const permissions = computed(() => permissionsFor(current()));
  const fake = {
    roles: current,
    permissions,
    isAuthenticated: signal(true),
    expiresAt: signal<number | null>(Date.parse('2030-01-01T12:00:00Z')),
    userId: signal('00000000-0000-4000-8000-000000000001'),
    lastEnd: signal(null),
    token: () => 'platform-token',
    has: (permission: PlatformPermission) => permissions().has(permission),
    hasAny: (list: readonly PlatformPermission[]) => list.some(permission => permissions().has(permission)),
    ended: [] as string[],
    end(reason: string) { this.ended.push(reason); }
  };
  return fake as typeof fake & PlatformSessionService;
}
