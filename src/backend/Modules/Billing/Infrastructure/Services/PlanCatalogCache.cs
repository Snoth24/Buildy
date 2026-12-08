using Buildy.BuildingBlocks.Application.Caching;
using Buildy.Modules.Billing.Domain.Plans;

namespace Buildy.Modules.Billing.Infrastructure.Services;

/// <summary>
/// Cache of the plan catalog (Tarea 14, docs/caching.md). Plans are global and only change through
/// migrations/seeding, so they are cached with <see cref="CacheScope.Global"/> under the
/// <see cref="Tag"/> tag. The tenant's subscription and usage are never cached: quotas must
/// always see the current values.
/// </summary>
internal static class PlanCatalogCache
{
    /// <summary>Remove this tag after changing plans (prices or limits).</summary>
    public const string Tag = "billing:plans";

    public const string AllPlansKey = "billing:plans:all:v2";

    public static readonly CacheOptions Options = new()
    {
        Scope = CacheScope.Global,
        Expiration = TimeSpan.FromHours(1)
    };

    public static readonly string[] Tags = [Tag];

    /// <remarks>
    /// Versioned (v2 added ObjectsPerWebsite): a snapshot cached with an older shape would read the new
    /// limit as "not configured" until it expired.
    /// </remarks>
    public static string LimitsKey(Guid planId) => $"billing:plans:limits:v2:{planId:N}";
}

/// <summary>The limits of one plan, as cached (no EF entity in the cache).</summary>
internal sealed record PlanLimitsSnapshot(
    Guid PlanId,
    string Name,
    int Websites,
    int PagesPerWebsite,
    int StorageMb,
    int CustomDomains,
    int AiGenerationsPerMonth,
    int LeadsPerMonth,
    int? ObjectsPerWebsite)
{
    public static PlanLimitsSnapshot From(BillingPlan plan) => new(
        plan.Id,
        plan.Name,
        plan.Websites,
        plan.PagesPerWebsite,
        plan.StorageMb,
        plan.CustomDomains,
        plan.AiGenerationsPerMonth,
        plan.LeadsPerMonth,
        plan.ObjectsPerWebsite);
}
