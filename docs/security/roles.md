# Roles and permissions

The shared authorization contract is in `Buildy.BuildingBlocks.Domain.Security`. `ICurrentUser` exposes the authenticated user ID, roles, and permission checks; endpoint handlers can use `.RequirePermission(Permissions.SitesWrite)`. The default policy handler requires an authenticated principal and evaluates permissions from its role claims.

These roles and permission constants are tenant-scoped. They do not grant global platform access. The separate Superadmin, support, and billing authorization contract is documented in [platform-admin.md](platform-admin.md) and must be enforced independently; no tenant role or permission may be treated as a platform role.

Identity stores these roles on tenant memberships. An access token represents
one active tenant membership and includes that tenant's role; a user's role in
another tenant is not carried into the token. Only an Owner can grant or revoke
the Owner role, and the final active Owner cannot be demoted.

| Role | Default permissions |
| --- | --- |
| Owner | All permissions |
| Admin | All except `billing.manage` |
| Editor | `sites.read`, `sites.write`, `sites.publish`, `leads.read`, `media.manage`, `ai.use` |
| Viewer | `sites.read`, `leads.read` |

Available permission constants are `sites.read`, `sites.write`, `sites.publish`, `sites.delete`, `leads.read`, `media.manage`, `domains.manage`, `ai.use`, `billing.manage`, and `users.manage`. A module may add permission requirements to an endpoint but must not depend on another module for role evaluation.

## Tenant resolution

`ITenantContext` reads the `tenant_id` claim and exposes whether the context is resolved. Public-host flows can use the scoped `ITenantContextSetter`; it refuses an empty tenant ID or a tenant that conflicts with an authenticated claim. The persistence adapter returns no current tenant until resolution, so tenant-scoped reads fail closed.

Audit records use `IAuditLogger` and `AuditActions`. The initial logger records action/resource details and metadata keys only; it deliberately does not log metadata values. Callers must still avoid placing secrets or unnecessary personal data in audit metadata.
