# Platform administrator authorization

## Status and scope

This document defines the SA-01 authorization contract for the Superadmin panel. SA-02 implements its separate platform-session and permission boundary. Administrative endpoints must use the server-side authorization contract before they are exposed.

The panel has three platform roles: `platform.superadmin`, `platform.support`, and `platform.billing`. Their authority is separate from tenant membership roles. The existing `Owner`, `Admin`, `Editor`, and `Viewer` roles remain tenant-scoped and must never grant platform access.

## Authority boundaries

- Platform roles are granted only through a controlled platform-operator provisioning process. Tenant registration, tenant administration APIs, and tenant role assignment cannot grant or modify them.
- A platform permission is evaluated from an authenticated platform identity, not from a tenant role, request-supplied tenant ID, or UI state.
- If an account can act in both contexts, its platform authority must be represented and checked separately from the active tenant membership. A tenant-scoped token must not gain platform authority because it has no `tenant_id` or because it contains an `Owner` role.
- A global operation must identify its target resource explicitly, apply the permission for that operation, and record an audit event. Tenant-scoped queries continue to fail closed when tenant resolution is missing.
- No platform role grants access to passwords, password hashes, refresh/reset tokens, signing keys, payment-card data, or other secrets.

## Platform role matrix

`Yes` means the role may perform the action, subject to the controls below. `Scoped` means only the minimum fields/events required for that role. An unlisted action is denied.

| Action | `platform.superadmin` | `platform.support` | `platform.billing` |
|---|---|---|---|
| Search/read the global tenant directory | Yes | Scoped: operational details | Scoped: tenant identifier/name and billing context |
| Suspend or reactivate a tenant | Yes | No | No |
| Read user and membership details | Yes | Scoped: access-support fields | No |
| Perform account-support actions (lock/unlock, revoke sessions, resend the existing invite/access flow) | Yes | Yes | No |
| Read tenant membership roles and effective permissions | Yes | Scoped: support context | No |
| Change a tenant membership role | Yes | No | No |
| Read subscription, plan, limits, and payment status | Yes | No | Yes |
| Change/cancel a subscription or plan through the existing Billing service | Yes | No | Yes |
| Confirm/reject a manual payment through the existing trusted Billing service | Yes | No | Yes |
| Read usage metrics | Yes | Scoped: operational support metrics | Scoped: quota and billing context |
| Read administrative audit events | Yes: all platform events | Scoped: support-related events | Scoped: billing-related events |
| Grant/revoke platform roles | Yes, with two-person control | No | No |

The matrix does not authorize support or billing staff to change tenant roles, suspend tenants, or grant platform access. `platform.superadmin` is the only role with broad platform authority, but it does not bypass the data-handling restrictions or audit requirements in this document.

## Permission contract

SA-02 and the endpoint owners should use explicit platform permission names equivalent to the following. These identifiers are proposed platform permissions; they are not the tenant `Permissions` constants in `Buildy.BuildingBlocks.Domain.Security`.

| Permission | Intended use | Roles |
|---|---|---|
| `platform.tenants.read` | Search and view tenant details | Superadmin; support and billing with the scopes in the matrix |
| `platform.tenants.status.write` | Suspend/reactivate a tenant | Superadmin |
| `platform.users.read` | Read the minimum user/membership details needed by an operation | Superadmin; scoped support |
| `platform.users.support` | Lock/unlock an account, revoke sessions, or resend an existing access flow | Superadmin, support |
| `platform.memberships.read` | Read a tenant's memberships and effective roles | Superadmin; scoped support |
| `platform.memberships.roles.write` | Change a role on an explicitly selected tenant membership | Superadmin |
| `platform.billing.read` | Read subscription, plan, limit, and payment status | Superadmin, billing |
| `platform.billing.subscriptions.write` | Change/cancel a subscription through the Billing service | Superadmin, billing |
| `platform.billing.payments.confirm` | Confirm/reject a manual payment through the trusted Billing service | Superadmin, billing |
| `platform.usage.read` | Read usage aggregates and quota state | Superadmin; scoped support and billing |
| `platform.audit.read` | Read all platform audit events | Superadmin |
| `platform.audit.read.support` | Read support-related audit events only | Support |
| `platform.audit.read.billing` | Read billing-related audit events only | Billing |
| `platform.access.roles.write` | Grant/revoke platform roles | Superadmin, subject to two-person control |

Authorization is default-deny. Possessing one permission does not imply any other permission, and tenant permission names such as `users.manage` or `billing.manage` are not aliases for platform permissions.

## Required controls

| Operation | Required controls |
|---|---|
| Suspend/reactivate tenant | Require `platform.tenants.status.write`, a non-empty reason, explicit confirmation, and an audit event. Document the effects on sign-in, existing sessions, APIs, and public sites before enabling the action. |
| Lock/unlock account or revoke sessions | Require `platform.users.support`, a reason, explicit target account, and an audit event. Use existing recovery/access flows; never reveal or set a user's password. |
| Change a membership role | Require `platform.memberships.roles.write`, explicit tenant and membership IDs, a reason, confirmation, and an audit event. Preserve the existing invariant that a tenant cannot lose its final active `Owner`. |
| Change/cancel subscription | Require `platform.billing.subscriptions.write`, a reason, confirmation, and the existing Billing service's validation and state transitions. |
| Confirm/reject manual payment | Require `platform.billing.payments.confirm`, a reason, explicit confirmation, idempotent execution through the trusted Billing service, and an audit event. A pending payment must not grant paid limits. |
| Grant/revoke any platform role | Require `platform.access.roles.write`, two distinct approvers, and an audit trail. The actor cannot approve their own elevation. Initial bootstrap and emergency revocation use a documented restricted break-glass procedure with two-person approval; do not replace this control with a public bootstrap endpoint. |

For all operations, audit the actor, permission/action, target, reason where required, outcome, and timestamp. Record only the minimum identifiers and metadata; do not log secret values or unnecessary personal/payment data. Audit records are not editable or deletable through the panel.

## Data visibility

- Support may see only fields needed to identify and resolve an access issue. User contact details should be masked in lists and revealed only when needed for a specific support operation.
- Billing may see only the tenant identifiers and subscription/payment references needed to perform Billing actions. Do not expose card/bank credentials or unrelated member details.
- Usage views show persisted, attributable usage and plan limits. Do not present estimated revenue or other financial metrics as actual values when the source data does not support them.
- Audit visibility is limited by the role matrix. A scoped role must not query or export the full global audit stream.

## Explicitly out of scope for this MVP

- Tenant-defined or arbitrary custom platform roles and permission editing.
- Impersonation or signing in as a tenant user.
- Direct editing of global authorization policies from the UI.
- Automatic card/payment-provider processing, fabricated payment confirmation, or bypassing the existing Billing service.
- Reading or exporting credentials, tokens, password hashes, or payment secrets.
- Bulk destructive operations without an independently designed approval and recovery workflow.

## Current implementation boundary

The existing shared `RolePermissionMap` and `Permissions` continue to describe tenant membership roles and permissions. SA-02 adds a separate platform permission map, platform-only claims, and a protected operator registry. Platform endpoint owners must use the exact permission constants above; no tenant role can satisfy a platform permission requirement.

## Platform authentication and bootstrap

SA-02 provisions platform operators from protected configuration; it does not add a public role-assignment or bootstrap endpoint. An already existing Buildy account must be email-confirmed and explicitly listed in `PlatformAccess:Operators` with one or more known platform roles. Registration and tenant membership APIs never write this configuration.

The platform login endpoint is `POST /api/platform/auth/login`. It verifies the existing account credentials, configured operator grant, and MFA requirement, then issues a short-lived access token without a refresh token. Invalid credentials and non-operator accounts receive the same unauthorized response. The endpoint is rate-limited and cannot create accounts or assign roles.

The platform JWT uses `sub`, `jti`, `platform_session=true`, and one or more `platform_role` claims. It deliberately contains neither `tenant_id` nor the tenant `role` claim. A platform permission check requires the platform-session marker, an active configured role for that user, and a session ID not listed for revocation. Tenant permissions continue to use only `RolePermissionMap`; a platform token therefore cannot use tenant endpoints that require tenant permissions or tenant context.

For local development, provision an existing user through user-secrets, replacing the placeholder with that user's ID:

```powershell
dotnet user-secrets set "PlatformAccess:Operators:0:UserId" "<confirmed-user-guid>" --project .\src\backend\Api\Buildy.Api.csproj
dotnet user-secrets set "PlatformAccess:Operators:0:Roles:0" "platform.superadmin" --project .\src\backend\Api\Buildy.Api.csproj
dotnet user-secrets set "PlatformAccess:AllowPasswordOnlyInDevelopment" "true" --project .\src\backend\Api\Buildy.Api.csproj
```

Run these commands from the repository root; the API project already has a `UserSecretsId`. Retrieve the account ID through the existing authenticated `/api/users/me` flow or a trusted operator process. Do not copy real IDs or operator settings into source control.

In deployed environments, provide the same settings through the approved protected configuration provider (for example, Azure Key Vault), never committed `appsettings` values. Configuration is validated at startup; malformed IDs, unknown/duplicate roles, and invalid token lifetimes prevent startup. The default access-token lifetime is 10 minutes and the maximum is 15 minutes. To revoke one session, add its JWT `jti` to `PlatformAccess:RevokedSessionIds`; removing a role from the operator configuration revokes that role. Restart the API after changing a provider that does not support reload. Permission checks also verify the current registry, so a revoked role/session is denied even while an unexpired token remains.

Production and staging platform logins require an enabled ASP.NET Identity authenticator and a valid one-time code. The password-only exception is accepted only in Development and only when explicitly enabled. The repository has no authenticator enrollment UI; production rollout is blocked until operator enrollment and recovery are handled by an approved operational procedure. Do not silently disable this requirement.

Platform roles are currently provisioned and revoked through protected configuration and the controlled two-person procedure. `platform.access.roles.write` is defined for the future administrative workflow but is not exposed as an endpoint in SA-02.

## Administrative audit (SA-08)

The existing `IAuditLogger` remains unchanged for tenant-scoped operational logs; it is not a persistent administrative audit store. Platform actions use the separate `IPlatformAuditLogger` contract and the append-only `platform.AuditLogs` table. The logger derives the actor, UTC timestamp, and correlation ID from the active platform request; it accepts only a valid non-revoked platform session and never stores arbitrary metadata, credentials, or personal-data snapshots.

Audit records include the exact platform permission, action, resource type and optional GUID, target tenant/user IDs, outcome, and a concise reason where required. `Support`, `Billing`, and `PlatformAccess` categories keep the stored event scope aligned with the corresponding SA-01 permissions. Both the endpoint and query service enforce these scopes.

The read-only endpoints are `GET /api/platform/audit` (`platform.audit.read`), `/support` (`platform.audit.read.support`), and `/billing` (`platform.audit.read.billing`); superadmin can read each scope. Pages are limited to 100 records, and successful reads are also audited. The persistence context rejects updates/deletes and no HTTP mutation routes are exposed. See [`platform-audit-contract.md`](../coordination/platform-audit-contract.md) for the emitter contract and Agent B/C integration requirements. Apply the `AddPlatformAuditLogs` Identity migration through the normal database migration process before exposing these routes in a deployed environment.
