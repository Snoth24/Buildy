# SA-08 platform audit contract

This contract is shared by Agents B and C for administrative operations. It is
separate from `IAuditLogger`: that logger emits tenant-aware operational logs,
does not persist records, and has no protected query contract.

## Writing events

Inject `IPlatformAuditLogger` and await `LogAsync(PlatformAuditEvent, ct)`.
The logger obtains `ActorUserId` from the authenticated platform session; callers
must not supply or infer an actor. A valid, non-revoked platform session and a
currently granted platform role are required. A successful event also requires
that the actor currently has the permission being recorded. Failed events can
record a denied or unsuccessful action for a valid platform operator.

`PlatformAuditEvent` contains:

| Field | Contract |
|---|---|
| `Category` | `Support`, `Billing`, or `PlatformAccess`; must match the permission scope below. |
| `Permission` | Exact `PlatformPermissions` constant used for the operation; never a tenant permission or alias. |
| `Action` | Stable action name, preferably a `PlatformAuditActions` constant. |
| `ResourceType`, `ResourceId` | Minimal resource type and optional opaque GUID; never an email, token, password, or free-form user data. |
| `TargetTenantId`, `TargetUserId` | Optional resource identifiers when relevant; no join or snapshot of personal data is stored. |
| `Outcome` | `Succeeded` or `Failed`; emit after the result is known and do not fire-and-forget. |
| `Reason` | Concise operational justification; required for tenant status, account support, session revocation, role change, subscription change/cancellation, and manual payment decisions. Maximum 500 characters; never include secrets or unnecessary personal/payment data. |

The logger assigns an opaque record ID, UTC timestamp, and correlation ID. It
does not accept arbitrary metadata. Persisting a record failure is surfaced to
the caller; callers must not return a success-shaped response when audit
recording failed.

### Category-to-permission boundary

| Category | Permissions |
|---|---|
| `Support` | `platform.tenants.read`, `platform.users.read`, `platform.users.support`, `platform.memberships.read`, `platform.usage.read`, `platform.audit.read.support` |
| `Billing` | `platform.tenants.read`, `platform.billing.read`, `platform.billing.subscriptions.write`, `platform.billing.payments.confirm`, `platform.usage.read`, `platform.audit.read.billing` |
| `PlatformAccess` | `platform.tenants.status.write`, `platform.memberships.roles.write`, `platform.audit.read`, `platform.access.roles.write` |

For shared read permissions such as `platform.tenants.read` and
`platform.usage.read`, choose the category matching the administrative context.
An event whose category and permission do not match is rejected.

```csharp
await platformAuditLogger.LogAsync(
    new PlatformAuditEvent(
        PlatformAuditCategory.Billing,
        PlatformPermissions.BillingPaymentsConfirm,
        PlatformAuditActions.ManualPaymentConfirmed,
        "manual-payment",
        paymentId,
        tenantId,
        null,
        PlatformAuditOutcome.Succeeded,
        reason),
    cancellationToken);
```

Log a failed outcome only after the operation's failure is known, preserve the
original failure, and propagate audit storage errors. Use the actual target
IDs and a short reason; do not log exception messages that may contain input
or provider data.

## Reading events

The read API is read-only and page-limited to 100 records:

| Endpoint | Required permission | Data |
|---|---|---|
| `GET /api/platform/audit?page=1&pageSize=50` | `platform.audit.read` | All categories |
| `GET /api/platform/audit/support?page=1&pageSize=50` | `platform.audit.read.support` or `platform.audit.read` | Support only |
| `GET /api/platform/audit/billing?page=1&pageSize=50` | `platform.audit.read.billing` or `platform.audit.read` | Billing only |

The service repeats the category permission check, so a caller cannot bypass
the endpoint policy by supplying another category or calling the service from
another server-side flow. Support and Billing readers cannot query
`PlatformAccess` events. Each authorized read is itself recorded as
`PlatformAuditActions.AuditRead` in its matching category. Tenant permissions
and tenant tokens grant no access. There are no API operations to edit or
delete audit records.

## Persistence and isolation

Records are stored in the separate `platform.AuditLogs` table, with no tenant
ownership interface, user/tenant foreign keys, or personal-data snapshots.
This intentionally avoids the tenant query filter; reads use a required
category permission and bounded SQL pagination. The Identity migration
`AddPlatformAuditLogs` creates the table and indexes. The EF context rejects
updates and deletes; audit records are only inserted by the platform logger.

## Integration notes

- Agent B: call the contract from SA-03/04/05 actions. Use `Support` for account
  support and scoped directory activity; use `PlatformAccess` for tenant
  suspension and membership-role changes.
- Agent C: call it from SA-06/07 actions. Use `Billing` for subscriptions,
  manual payments, and billing/usage context.
- Record only the outcome the existing domain service actually reached. Do not
  invent successful payment confirmation or infer metrics not present in the
  source data.
