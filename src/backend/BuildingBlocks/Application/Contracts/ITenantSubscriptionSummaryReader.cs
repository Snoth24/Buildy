namespace Buildy.BuildingBlocks.Application.Contracts;

/// <summary>
/// Read-only subscription summary of any tenant, for the platform tenant directory (SA-03).
/// Implemented by Billing (Agent C, SA-06); until then the directory reports the subscription as
/// not available. Callers must already be authorized for platform-wide reads.
/// </summary>
public interface ITenantSubscriptionSummaryReader
{
    Task<TenantSubscriptionSummary?> GetAsync(Guid tenantId, CancellationToken ct = default);
}

/// <param name="PlanCode">Code of the plan in force (the confirmed one, never a pending change).</param>
/// <param name="Status">Subscription status as Billing stores it.</param>
public sealed record TenantSubscriptionSummary(
    string PlanCode,
    string PlanName,
    string Status,
    DateTimeOffset? CurrentPeriodEndUtc);
