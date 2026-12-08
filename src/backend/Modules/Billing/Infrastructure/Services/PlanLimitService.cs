using System.Data;
using Buildy.BuildingBlocks.Application.Caching;
using Buildy.BuildingBlocks.Application.Contracts;
using Buildy.BuildingBlocks.Domain.MultiTenancy;
using Buildy.Modules.Billing.Application.Contracts;
using Buildy.Modules.Billing.Domain.Plans;
using Buildy.Modules.Billing.Domain.Subscriptions;
using Buildy.Modules.Billing.Domain.Usage;
using Buildy.Modules.Billing.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Buildy.Modules.Billing.Infrastructure.Services;

public sealed class PlanLimitService(
    BillingDbContext dbContext,
    ITenantContext tenantContext,
    TimeProvider timeProvider,
    ICacheService? cache = null) : IPlanLimitService
{
    public async Task<PlanCheckResult> CheckAsync(
        PlanLimit limit,
        int requested = 1,
        CancellationToken ct = default) =>
        await CheckCoreAsync(limit, null, requested, ct);

    public Task<PlanCheckResult> CheckScopedAsync(
        PlanLimit limit,
        string scopeKey,
        int requested = 1,
        CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(scopeKey);
        return CheckCoreAsync(limit, NormalizeScopeKey(scopeKey), requested, ct);
    }

    private async Task<PlanCheckResult> CheckCoreAsync(
        PlanLimit limit,
        string? scopeKey,
        int requested,
        CancellationToken ct)
    {
        if (requested < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(requested));
        }

        var tenantId = RequireTenant();
        var now = timeProvider.GetUtcNow();
        var plan = await GetEffectivePlanAsync(now, ct);
        var current = await GetCurrentUsageAsync(tenantId, limit, scopeKey, now, ct);
        var max = GetMaximum(plan, limit);
        var allowed = (long)current + requested <= max;

        return new PlanCheckResult(
            allowed,
            limit,
            current,
            max,
            allowed ? null : $"The {limit} limit for the {plan.Name} plan has been reached.",
            plan.Name);
    }

    public async Task RegisterUsageAsync(
        PlanLimit limit,
        int amount,
        CancellationToken ct = default) =>
        await RegisterUsageCoreAsync(limit, null, amount, ct);

    public Task ReleaseUsageAsync(
        PlanLimit limit,
        int amount,
        DateTimeOffset consumedAtUtc,
        CancellationToken ct = default)
    {
        if (amount <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(amount));
        }

        return RegisterUsageCoreAsync(
            limit,
            null,
            -amount,
            ct,
            allowMonthlyRelease: true,
            usageAtUtc: consumedAtUtc);
    }

    public Task RegisterScopedUsageAsync(
        PlanLimit limit,
        string scopeKey,
        int amount,
        CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(scopeKey);
        return RegisterUsageCoreAsync(limit, NormalizeScopeKey(scopeKey), amount, ct);
    }

    private async Task RegisterUsageCoreAsync(
        PlanLimit limit,
        string? scopeKey,
        int amount,
        CancellationToken ct,
        bool allowMonthlyRelease = false,
        DateTimeOffset? usageAtUtc = null)
    {
        if (amount == 0)
        {
            throw new ArgumentOutOfRangeException(nameof(amount));
        }

        if (!allowMonthlyRelease &&
            amount < 0 &&
            limit is PlanLimit.AiGenerationsPerMonth or PlanLimit.LeadsPerMonth)
        {
            throw new ArgumentOutOfRangeException(nameof(amount), "Monthly consumption cannot be reversed.");
        }

        var tenantId = RequireTenant();
        var now = timeProvider.GetUtcNow();
        await using var transaction = dbContext.Database.IsRelational()
            ? await dbContext.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct)
            : null;

        var usagePeriod = GetUsagePeriod(limit, usageAtUtc ?? now);
        var usage = await dbContext.Usages
            .SingleOrDefaultAsync(
                item => item.LimitCode == limit.ToString() &&
                        item.ScopeKey == (scopeKey ?? string.Empty) &&
                        item.PeriodStart == usagePeriod,
                ct);

        if (usage is null)
        {
            if (amount < 0)
            {
                throw new InvalidOperationException("Usage cannot be reduced below zero.");
            }

            usage = new BillingUsage(Guid.NewGuid(), tenantId, limit.ToString(), scopeKey, usagePeriod);
            dbContext.Usages.Add(usage);
        }

        if (amount > 0)
        {
            var check = await CheckCoreAsync(limit, scopeKey, amount, ct);
            if (!check.Allowed)
            {
                throw new PlanLimitExceededException(check);
            }
        }

        usage.Adjust(amount);
        await dbContext.SaveChangesAsync(ct);
        if (transaction is not null)
        {
            await transaction.CommitAsync(ct);
        }
    }

    private Guid RequireTenant()
    {
        if (!tenantContext.IsResolved || tenantContext.TenantId == Guid.Empty)
        {
            throw new InvalidOperationException("Plan limits require an authenticated tenant.");
        }

        return tenantContext.TenantId;
    }

    private async Task<PlanLimitsSnapshot> GetEffectivePlanAsync(DateTimeOffset now, CancellationToken ct)
    {
        // The subscription is always read: quotas must see plan changes immediately.
        var subscription = await dbContext.Subscriptions
            .AsNoTracking()
            .SingleOrDefaultAsync(ct);
        var planId = subscription is { Status: SubscriptionStatus.Active } &&
                     subscription.CurrentPeriodEnd > now
            ? subscription.PlanId
            : BuiltInPlans.FreeId;

        // The plan catalog is global and rarely changes (docs/caching.md).
        return cache is null
            ? await LoadPlanLimitsAsync(planId, ct)
            : await cache.GetOrCreateAsync(
                PlanCatalogCache.LimitsKey(planId),
                token => new ValueTask<PlanLimitsSnapshot>(LoadPlanLimitsAsync(planId, token)),
                PlanCatalogCache.Options,
                PlanCatalogCache.Tags,
                ct);
    }

    private async Task<PlanLimitsSnapshot> LoadPlanLimitsAsync(Guid planId, CancellationToken ct) =>
        PlanLimitsSnapshot.From(await dbContext.Plans
            .AsNoTracking()
            .SingleAsync(plan => plan.Id == planId, ct));

    private async Task<int> GetCurrentUsageAsync(
        Guid tenantId,
        PlanLimit limit,
        string? scopeKey,
        DateTimeOffset now,
        CancellationToken ct)
    {
        var periodStart = GetUsagePeriod(limit, now);
        return await dbContext.Usages
            .AsNoTracking()
            .Where(item => item.TenantId == tenantId &&
                           item.LimitCode == limit.ToString() &&
                           item.ScopeKey == (scopeKey ?? string.Empty) &&
                           item.PeriodStart == periodStart)
            .Select(item => (int?)item.Amount)
            .SingleOrDefaultAsync(ct) ?? 0;
    }

    private static int GetMaximum(PlanLimitsSnapshot plan, PlanLimit limit) =>
        limit switch
        {
            PlanLimit.Websites => plan.Websites,
            PlanLimit.PagesPerWebsite => plan.PagesPerWebsite,
            PlanLimit.StorageMb => plan.StorageMb,
            PlanLimit.CustomDomains => plan.CustomDomains,
            PlanLimit.AiGenerationsPerMonth => plan.AiGenerationsPerMonth,
            PlanLimit.LeadsPerMonth => plan.LeadsPerMonth,
            PlanLimit.ObjectsPerWebsite => plan.ObjectsPerWebsite ?? int.MaxValue,
            _ => throw new ArgumentOutOfRangeException(nameof(limit))
        };

    private static DateTimeOffset GetUsagePeriod(PlanLimit limit, DateTimeOffset now) =>
        limit is PlanLimit.AiGenerationsPerMonth or PlanLimit.LeadsPerMonth
            ? new DateTimeOffset(now.Year, now.Month, 1, 0, 0, 0, TimeSpan.Zero)
            : DateTimeOffset.UnixEpoch;

    private static string NormalizeScopeKey(string scopeKey) => scopeKey.Trim();
}
