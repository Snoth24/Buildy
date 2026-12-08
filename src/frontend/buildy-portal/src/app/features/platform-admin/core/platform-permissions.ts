/**
 * Platform permissions and roles (SA-01 matrix, docs/security/platform-admin.md).
 *
 * Mirror of Agent A's PlatformPermissions / PlatformRolePermissionMap. It only decides what the
 * panel SHOWS: the API authorizes every call from the platform_role claims of the token, so a
 * stale copy here can hide a button or show one that answers 403, never grant access.
 */

export const PLATFORM_PERMISSIONS = {
  tenantsRead: 'platform.tenants.read',
  tenantsStatusWrite: 'platform.tenants.status.write',
  usersRead: 'platform.users.read',
  usersSupport: 'platform.users.support',
  membershipsRead: 'platform.memberships.read',
  membershipRolesWrite: 'platform.memberships.roles.write',
  billingRead: 'platform.billing.read',
  billingSubscriptionsWrite: 'platform.billing.subscriptions.write',
  billingPaymentsConfirm: 'platform.billing.payments.confirm',
  usageRead: 'platform.usage.read',
  auditRead: 'platform.audit.read',
  auditReadSupport: 'platform.audit.read.support',
  auditReadBilling: 'platform.audit.read.billing',
  accessRolesWrite: 'platform.access.roles.write'
} as const;

export type PlatformPermission = (typeof PLATFORM_PERMISSIONS)[keyof typeof PLATFORM_PERMISSIONS];

export const PLATFORM_ROLES = {
  superAdmin: 'platform.superadmin',
  support: 'platform.support',
  billing: 'platform.billing'
} as const;

const P = PLATFORM_PERMISSIONS;

const PERMISSIONS_BY_ROLE: Record<string, readonly PlatformPermission[]> = {
  [PLATFORM_ROLES.superAdmin]: Object.values(P),
  [PLATFORM_ROLES.support]: [P.tenantsRead, P.usersRead, P.usersSupport, P.membershipsRead, P.usageRead, P.auditReadSupport],
  [PLATFORM_ROLES.billing]: [
    P.tenantsRead,
    P.billingRead,
    P.billingSubscriptionsWrite,
    P.billingPaymentsConfirm,
    P.usageRead,
    P.auditReadBilling
  ]
};

export const ROLE_LABELS: Record<string, string> = {
  [PLATFORM_ROLES.superAdmin]: 'Superadmin',
  [PLATFORM_ROLES.support]: 'Soporte',
  [PLATFORM_ROLES.billing]: 'Facturación'
};

/** Union of the permissions of the given roles (case-insensitive, unknown roles grant nothing). */
export function permissionsFor(roles: readonly string[]): ReadonlySet<PlatformPermission> {
  const granted = new Set<PlatformPermission>();
  for (const role of roles) {
    for (const permission of PERMISSIONS_BY_ROLE[role.toLowerCase()] ?? []) granted.add(permission);
  }
  return granted;
}
