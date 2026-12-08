using Buildy.BuildingBlocks.Application.Contracts;

namespace Buildy.Modules.Billing.Application.Contracts.Admin;

/// <summary>
/// How close a tenant is to a quota. Near: 80-99 %. AtLimit: exactly the limit (nothing more can be
/// added). Over: above the limit (possible after a plan downgrade; existing content stays).
/// </summary>
public enum QuotaState
{
    Ok,
    Near,
    AtLimit,
    Over
}

/// <summary>Percent from which a quota counts as Near.</summary>
public static class QuotaThresholds
{
    public const int NearPercent = 80;
}

/// <summary>
/// Platform usage overview (SA-07). Every figure comes from Billing's persisted data: the quota
/// ledger (billing.Usages, kept by Sites and AI on every add/remove), subscriptions and manual
/// payments. Tenants and users are not counted here: they live in Identity (directory, SA-03/04).
/// There is no revenue figure: payments are manual and there is no invoicing.
/// </summary>
public sealed record PlatformUsageOverview(
    DateTimeOffset GeneratedAtUtc,
    DateTimeOffset MonthStartUtc,
    int TenantsWithSubscription,
    IReadOnlyList<PlanTenantCount> TenantsByPlan,
    IReadOnlyList<SubscriptionStatusCount> SubscriptionsByStatus,
    int PendingPayments,
    IReadOnlyList<QuotaTotal> Totals,
    int TenantsWithUsage,
    int TenantsNearLimit,
    int TenantsAtLimit,
    int TenantsOverLimit);

/// <summary>Tenants with a subscription by the plan in force (lapsed or cancelled count as Free).</summary>
public sealed record PlanTenantCount(string PlanCode, string PlanName, int Tenants);

public sealed record SubscriptionStatusCount(string Status, int Subscriptions);

/// <summary>
/// Sum over all tenants for the current period: monthly quotas (AI, leads) for this calendar
/// month (UTC), the others as currently held.
/// </summary>
public sealed record QuotaTotal(PlanLimit Limit, long Total, bool Monthly);

/// <summary>Filters of the per-tenant usage list.</summary>
public sealed record TenantUsageQuery(
    Guid? TenantId = null,
    string? PlanCode = null,
    QuotaState? MinState = null,
    PlanLimit? Limit = null,
    int Page = 1,
    int PageSize = 25);

/// <summary>
/// Quota consumption of one tenant, sorted worst first. Only tenants with recorded usage appear.
/// </summary>
public sealed record TenantUsageRow(
    Guid TenantId,
    string PlanCode,
    QuotaState WorstState,
    int WorstPercent,
    IReadOnlyList<QuotaUsage> Quotas);

/// <summary>
/// Used is the tenant total for tenant-wide quotas and the fullest website for per-website quotas
/// (PagesPerWebsite, ObjectsPerWebsite). Max null: the plan does not limit it.
/// </summary>
public sealed record QuotaUsage(PlanLimit Limit, int Used, int? Max, int Percent, QuotaState State);

public interface IPlatformUsageService
{
    Task<PlatformUsageOverview> GetOverviewAsync(CancellationToken cancellationToken);

    Task<BillingAdminPage<TenantUsageRow>> SearchTenantsAsync(TenantUsageQuery query, CancellationToken cancellationToken);
}
