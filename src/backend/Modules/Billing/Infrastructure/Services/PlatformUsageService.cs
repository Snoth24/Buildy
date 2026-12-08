using Buildy.BuildingBlocks.Application.Contracts;
using Buildy.Modules.Billing.Application.Contracts.Admin;
using Buildy.Modules.Billing.Domain.Payments;
using Buildy.Modules.Billing.Domain.Plans;
using Buildy.Modules.Billing.Domain.Subscriptions;
using Buildy.Modules.Billing.Domain.Usage;
using Buildy.Modules.Billing.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Buildy.Modules.Billing.Infrastructure.Services;

/// <summary>One quota of one tenant in the current period, with its plan maximum (SQL projection).</summary>
public sealed class TenantQuotaRow
{
    public Guid TenantId { get; init; }

    public string PlanCode { get; init; } = string.Empty;

    public string LimitCode { get; init; } = string.Empty;

    public int Used { get; init; }

    /// <summary>-1: not limited by the plan.</summary>
    public int Max { get; init; }

    public int Percent { get; init; }

    /// <summary>(int)QuotaState.</summary>
    public int Rank { get; init; }
}

/// <summary>A tenant's worst quota (SQL projection used for filtering, sorting and paging).</summary>
public sealed class TenantWorstRow
{
    public Guid TenantId { get; init; }

    public string PlanCode { get; init; } = string.Empty;

    public int WorstRank { get; init; }

    public int WorstPercent { get; init; }
}

/// <summary>
/// SA-07 usage dashboard. Aggregates run in the database (grouping, the plan in force per tenant
/// as a correlated subquery, percent and state as SQL expressions); pages are bounded and the
/// per-tenant detail of a page is one more query. Cross-tenant reads use IgnoreQueryFilters only
/// here; callers are authorized with platform.usage.read. Only tenant ids and counts are
/// returned: no names, contacts or payment data.
/// </summary>
public sealed class PlatformUsageService(BillingDbContext dbContext, TimeProvider timeProvider) : IPlatformUsageService
{
    private const string Monthly1 = nameof(PlanLimit.AiGenerationsPerMonth);
    private const string Monthly2 = nameof(PlanLimit.LeadsPerMonth);

    public async Task<PlatformUsageOverview> GetOverviewAsync(CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var monthStart = MonthStart(now);
        var freeId = BuiltInPlans.FreeId;
        var subscriptions = dbContext.Subscriptions.IgnoreQueryFilters().AsNoTracking();

        var byPlan = await subscriptions
            .Select(item => item.Status == SubscriptionStatus.Active && item.CurrentPeriodEnd > now ? item.PlanId : freeId)
            .GroupBy(planId => planId)
            .Select(group => new { PlanId = group.Key, Tenants = group.Count() })
            .ToListAsync(cancellationToken);
        var plans = await dbContext.Plans.AsNoTracking()
            .OrderBy(plan => plan.MonthlyPriceMinorUnits)
            .Select(plan => new { plan.Id, plan.Code, plan.Name })
            .ToListAsync(cancellationToken);
        var tenantsByPlan = plans
            .Select(plan => new PlanTenantCount(plan.Code, plan.Name, byPlan.FirstOrDefault(item => item.PlanId == plan.Id)?.Tenants ?? 0))
            .ToList();

        var byStatus = await subscriptions
            .GroupBy(item => item.Status)
            .Select(group => new { Status = group.Key, Count = group.Count() })
            .ToListAsync(cancellationToken);

        var pendingPayments = await dbContext.Payments.IgnoreQueryFilters().AsNoTracking()
            .CountAsync(item => item.Status == PaymentStatus.Pending && item.DueAt > now, cancellationToken);

        var totals = await CurrentUsages(dbContext, monthStart)
            .GroupBy(item => item.LimitCode)
            .Select(group => new { LimitCode = group.Key, Total = group.Sum(item => (long)item.Amount) })
            .ToListAsync(cancellationToken);

        var states = await TenantWorst(QuotaRows(dbContext, now))
            .GroupBy(item => item.WorstRank)
            .Select(group => new { Rank = group.Key, Tenants = group.Count() })
            .ToListAsync(cancellationToken);
        int Count(QuotaState state) => states.FirstOrDefault(item => item.Rank == (int)state)?.Tenants ?? 0;

        return new PlatformUsageOverview(
            now,
            monthStart,
            byPlan.Sum(item => item.Tenants),
            tenantsByPlan,
            byStatus.OrderBy(item => item.Status).Select(item => new SubscriptionStatusCount(item.Status.ToString(), item.Count)).ToList(),
            pendingPayments,
            Enum.GetValues<PlanLimit>()
                .Select(limit => new QuotaTotal(
                    limit,
                    totals.FirstOrDefault(item => item.LimitCode == limit.ToString())?.Total ?? 0,
                    IsMonthly(limit)))
                .ToList(),
            states.Sum(item => item.Tenants),
            Count(QuotaState.Near),
            Count(QuotaState.AtLimit),
            Count(QuotaState.Over));
    }

    public async Task<BillingAdminPage<TenantUsageRow>> SearchTenantsAsync(
        TenantUsageQuery query,
        CancellationToken cancellationToken)
    {
        var page = Math.Max(1, query.Page);
        var size = Math.Clamp(query.PageSize, 1, BillingAdminService.MaxPageSize);
        var now = timeProvider.GetUtcNow();

        var rows = QuotaRows(dbContext, now);
        if (query.TenantId is Guid tenantId)
        {
            rows = rows.Where(item => item.TenantId == tenantId);
        }

        if (!string.IsNullOrWhiteSpace(query.PlanCode))
        {
            var planCode = query.PlanCode.Trim().ToLowerInvariant();
            rows = rows.Where(item => item.PlanCode == planCode);
        }

        if (query.Limit is PlanLimit limit)
        {
            var limitCode = limit.ToString();
            rows = rows.Where(item => item.LimitCode == limitCode);
        }

        var tenants = TenantWorst(rows);
        if (query.MinState is QuotaState minState)
        {
            var minRank = (int)minState;
            tenants = tenants.Where(item => item.WorstRank >= minRank);
        }

        var total = await tenants.CountAsync(cancellationToken);
        var pageRows = await tenants
            .OrderByDescending(item => item.WorstRank)
            .ThenByDescending(item => item.WorstPercent)
            .ThenBy(item => item.TenantId)
            .Skip((page - 1) * size)
            .Take(size)
            .ToListAsync(cancellationToken);

        // Detail of this page only: one query, every quota of the listed tenants.
        var ids = pageRows.Select(item => item.TenantId).ToList();
        var details = ids.Count == 0
            ? []
            : await QuotaRows(dbContext, now).Where(item => ids.Contains(item.TenantId)).ToListAsync(cancellationToken);

        var items = pageRows
            .Select(tenant => new TenantUsageRow(
                tenant.TenantId,
                tenant.PlanCode,
                (QuotaState)tenant.WorstRank,
                tenant.WorstPercent,
                details.Where(item => item.TenantId == tenant.TenantId)
                    .Select(ToQuota)
                    .OfType<QuotaUsage>()
                    .OrderByDescending(item => item.State)
                    .ThenByDescending(item => item.Percent)
                    .ToList()))
            .ToList();

        return new BillingAdminPage<TenantUsageRow>(items, page, size, total);
    }

    /// <summary>Ledger rows of the current period: this month for monthly quotas, the running count for the rest.</summary>
    public static IQueryable<BillingUsage> CurrentUsages(BillingDbContext dbContext, DateTimeOffset monthStart)
    {
        var epoch = DateTimeOffset.UnixEpoch;
        return dbContext.Usages.IgnoreQueryFilters().AsNoTracking()
            .Where(item => item.LimitCode == Monthly1 || item.LimitCode == Monthly2
                ? item.PeriodStart == monthStart
                : item.PeriodStart == epoch);
    }

    /// <summary>
    /// One row per tenant and quota with the maximum of the plan in force (Free when the
    /// subscription lapsed, was cancelled or does not exist), percent and state. Per-website
    /// quotas take the fullest website (MAX over scopes); tenant-wide ones have one row.
    /// </summary>
    public static IQueryable<TenantQuotaRow> QuotaRows(BillingDbContext dbContext, DateTimeOffset now)
    {
        var freeId = BuiltInPlans.FreeId;
        var activeSubscriptions = dbContext.Subscriptions.IgnoreQueryFilters().AsNoTracking()
            .Where(item => item.Status == SubscriptionStatus.Active && item.CurrentPeriodEnd > now);

        var used = CurrentUsages(dbContext, MonthStart(now))
            .GroupBy(item => new { item.TenantId, item.LimitCode })
            .Select(group => new { group.Key.TenantId, group.Key.LimitCode, Used = group.Max(item => item.Amount) });

        var withMax =
            from usage in used
            let planId = activeSubscriptions
                .Where(item => item.TenantId == usage.TenantId)
                .Select(item => (Guid?)item.PlanId)
                .FirstOrDefault() ?? freeId
            from plan in dbContext.Plans.AsNoTracking()
            where plan.Id == planId
            select new
            {
                usage.TenantId,
                plan.Code,
                usage.LimitCode,
                usage.Used,
                Max = usage.LimitCode == nameof(PlanLimit.Websites) ? plan.Websites
                    : usage.LimitCode == nameof(PlanLimit.PagesPerWebsite) ? plan.PagesPerWebsite
                    : usage.LimitCode == nameof(PlanLimit.StorageMb) ? plan.StorageMb
                    : usage.LimitCode == nameof(PlanLimit.CustomDomains) ? plan.CustomDomains
                    : usage.LimitCode == nameof(PlanLimit.AiGenerationsPerMonth) ? plan.AiGenerationsPerMonth
                    : usage.LimitCode == nameof(PlanLimit.LeadsPerMonth) ? plan.LeadsPerMonth
                    : usage.LimitCode == nameof(PlanLimit.ObjectsPerWebsite) ? plan.ObjectsPerWebsite ?? -1
                    : -1
            };

        var near = QuotaThresholds.NearPercent;
        return withMax.Select(item => new TenantQuotaRow
        {
            TenantId = item.TenantId,
            PlanCode = item.Code,
            LimitCode = item.LimitCode,
            Used = item.Used,
            Max = item.Max,
            Percent = item.Max > 0 ? item.Used * 100 / item.Max : 0,
            Rank = item.Max < 0 || (item.Max == 0 && item.Used == 0) ? (int)QuotaState.Ok
                : item.Used > item.Max ? (int)QuotaState.Over
                : item.Used == item.Max ? (int)QuotaState.AtLimit
                : item.Used * 100 >= near * item.Max ? (int)QuotaState.Near
                : (int)QuotaState.Ok
        });
    }

    /// <summary>Worst quota per tenant.</summary>
    public static IQueryable<TenantWorstRow> TenantWorst(IQueryable<TenantQuotaRow> rows) =>
        rows.GroupBy(item => new { item.TenantId, item.PlanCode })
            .Select(group => new TenantWorstRow
            {
                TenantId = group.Key.TenantId,
                PlanCode = group.Key.PlanCode,
                WorstRank = group.Max(item => item.Rank),
                WorstPercent = group.Max(item => item.Percent)
            });

    private static QuotaUsage? ToQuota(TenantQuotaRow row) =>
        Enum.TryParse<PlanLimit>(row.LimitCode, out var limit)
            ? new QuotaUsage(limit, row.Used, row.Max < 0 ? null : row.Max, row.Percent, (QuotaState)row.Rank)
            : null;

    private static bool IsMonthly(PlanLimit limit) =>
        limit is PlanLimit.AiGenerationsPerMonth or PlanLimit.LeadsPerMonth;

    private static DateTimeOffset MonthStart(DateTimeOffset now) =>
        new(now.Year, now.Month, 1, 0, 0, 0, TimeSpan.Zero);
}
