using Buildy.BuildingBlocks.SharedKernel.Domain;

namespace Buildy.Modules.Billing.Application.Contracts.Admin;

/// <summary>
/// Platform administration of subscriptions and manual payments (SA-06).
///
/// Reads cross tenants explicitly; actions always name the target tenant and run the existing
/// tenant Billing rules (<see cref="IBillingService"/>) scoped to that tenant, so a paid plan
/// still waits for a confirmed payment. Callers must authorize with a platform permission
/// before calling (the API does); this service does not see tenant roles.
/// </summary>
public interface IBillingAdminService
{
    Task<BillingAdminPage<BillingSubscriptionRow>> SearchSubscriptionsAsync(
        BillingSubscriptionQuery query,
        CancellationToken cancellationToken);

    Task<BillingAdminPage<BillingPaymentRow>> SearchPaymentsAsync(
        BillingPaymentQuery query,
        CancellationToken cancellationToken);

    Task<BillingTenantDetail> GetTenantAsync(Guid tenantId, CancellationToken cancellationToken);

    /// <summary>Confirms a pending manual payment of the tenant. Idempotent: a confirmed payment returns Changed = false.</summary>
    Task<Result<BillingPaymentActionResult>> ConfirmPaymentAsync(
        Guid tenantId,
        string providerReference,
        BillingAdminActor actor,
        CancellationToken cancellationToken);

    /// <summary>Rejects (cancels) a pending manual payment and its pending change. Idempotent.</summary>
    Task<Result<BillingPaymentActionResult>> RejectPaymentAsync(
        Guid tenantId,
        string providerReference,
        BillingAdminActor actor,
        CancellationToken cancellationToken);

    /// <summary>
    /// Requests a plan change for the tenant with the tenant rules: a paid plan creates a
    /// pending manual payment (no paid limits until confirmed); Free applies at once.
    /// </summary>
    Task<Result<BillingChangeResult>> ChangePlanAsync(
        Guid tenantId,
        string planCode,
        BillingAdminActor actor,
        CancellationToken cancellationToken);

    /// <summary>Schedules the cancellation of the tenant's paid subscription at period end.</summary>
    Task<Result<BillingSubscriptionSummary>> CancelAtPeriodEndAsync(
        Guid tenantId,
        BillingAdminActor actor,
        CancellationToken cancellationToken);
}
