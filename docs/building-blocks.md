# Shared BuildingBlocks

Modules reference shared Domain, Application, and Infrastructure contracts; they must not reference another business module. Identity and Billing register the shared runtime through `AddBuildyPersistence`, which also registers `ICurrentTenant`, `ITenantContext`, `ITenantContextSetter`, `ICurrentUser`, permission authorization, and `IAuditLogger`. Sites can consume these same contracts without depending on Identity or Billing.

`SharedKernel` contains entities, aggregate roots, domain events, tenant ownership, results, errors, and the common activity source. `Application` contains CQRS contracts, plan-limit contracts, cache contracts, and event/notification contracts. The cache and Outbox implementations remain in their corresponding later tasks; modules must not access Redis directly.

Aspire ServiceDefaults exports the `Buildy` activity source alongside its ASP.NET Core, HTTP client, runtime, and logging instrumentation. Shared APIs are intentionally provider-neutral so module implementations remain replaceable.

Billing provides the tenant-aware `IPlanLimitService`. It checks the current plan
and usage before a module consumes a quota, then records usage after a successful
operation. The service applies monthly UTC periods to AI generations and leads;
resource counters must be decremented when resources are removed. Per-resource
quotas such as pages per website use the scoped check and registration methods.
A module should not trust frontend plan checks as enforcement.
