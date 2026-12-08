using Buildy.BuildingBlocks.Application.Contracts;
using Buildy.Modules.Billing.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Buildy.Modules.Billing.Infrastructure.Services;

/// <summary>
/// Subscription summary of any tenant for the platform tenant directory (Agent B, SA-03).
/// Returns the plan in force (the confirmed one, never a pending change) and the stored status;
/// null when the tenant never used Billing (implicit Free). Cross-tenant on purpose: the
/// caller (the platform directory) is authorized with a platform permission.
/// </summary>
public sealed class BillingTenantSubscriptionSummaryReader(BillingDbContext dbContext) : ITenantSubscriptionSummaryReader
{
    public async Task<TenantSubscriptionSummary?> GetAsync(Guid tenantId, CancellationToken ct = default)
    {
        var row = await (
                from subscription in dbContext.Subscriptions.IgnoreQueryFilters().AsNoTracking()
                where subscription.TenantId == tenantId
                join plan in dbContext.Plans.AsNoTracking() on subscription.PlanId equals plan.Id
                select new { plan.Code, plan.Name, subscription.Status, subscription.CurrentPeriodEnd })
            .SingleOrDefaultAsync(ct);

        return row is null
            ? null
            : new TenantSubscriptionSummary(row.Code, row.Name, row.Status.ToString(), row.CurrentPeriodEnd);
    }
}
