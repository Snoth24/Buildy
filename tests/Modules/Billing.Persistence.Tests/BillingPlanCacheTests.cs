using Buildy.BuildingBlocks.Application.Caching;
using Buildy.BuildingBlocks.Application.Contracts;
using Buildy.BuildingBlocks.Caching;
using Buildy.BuildingBlocks.Domain.MultiTenancy;
using Buildy.BuildingBlocks.Domain.Security;
using Buildy.BuildingBlocks.Infrastructure.Events;
using Buildy.Modules.Billing.Domain.Plans;
using Buildy.Modules.Billing.Infrastructure.Payments;
using Buildy.Modules.Billing.Infrastructure.Persistence;
using Buildy.Modules.Billing.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Buildy.Modules.Billing.Persistence.Tests;

/// <summary>
/// Tarea 14: the plan catalog is cached globally and invalidated with the "billing:plans" tag;
/// the tenant's subscription is not cached, so plan changes apply to quotas immediately.
/// </summary>
public sealed class BillingPlanCacheTests
{
    [Fact]
    public async Task Plan_limits_come_from_the_cache_until_the_plans_tag_is_removed()
    {
        await using var cacheHost = CacheHost.Create();
        var tenant = new Tenant(Guid.NewGuid());
        await using var context = await CreateContextAsync(tenant);
        var cache = cacheHost.For(tenant);
        var limits = new PlanLimitService(context, tenant, TimeProvider.System, cache);

        Assert.Equal(1, (await limits.CheckAsync(PlanLimit.Websites)).Max);

        await SetFreeWebsitesAsync(context, 3);
        Assert.Equal(1, (await limits.CheckAsync(PlanLimit.Websites)).Max); // cached catalog

        await cache.RemoveByTagAsync("billing:plans");
        Assert.Equal(3, (await limits.CheckAsync(PlanLimit.Websites)).Max);
    }

    [Fact]
    public async Task A_confirmed_plan_change_applies_to_quotas_immediately()
    {
        await using var cacheHost = CacheHost.Create();
        var tenant = new Tenant(Guid.NewGuid());
        await using var context = await CreateContextAsync(tenant);
        var cache = cacheHost.For(tenant);
        var billing = new BillingService(context, tenant, new ManualPaymentProvider(TimeProvider.System), new NullAudit(), TimeProvider.System, cache);
        var limits = new PlanLimitService(context, tenant, TimeProvider.System, cache);

        Assert.Equal(1, (await limits.CheckAsync(PlanLimit.Websites)).Max);

        var change = await billing.ChangePlanAsync("pro", CancellationToken.None);
        await billing.ConfirmManualPaymentAsync(change.Value!.Payment!.ProviderReference, CancellationToken.None);

        Assert.Equal(5, (await limits.CheckAsync(PlanLimit.Websites)).Max);
    }

    [Fact]
    public async Task The_plan_list_is_shared_by_tenants_and_refreshed_by_tag()
    {
        await using var cacheHost = CacheHost.Create();
        var tenantA = new Tenant(Guid.NewGuid());
        var tenantB = new Tenant(Guid.NewGuid());
        var databaseName = Guid.NewGuid().ToString();
        await using var contextA = await CreateContextAsync(tenantA, databaseName);
        await using var contextB = await CreateContextAsync(tenantB, databaseName);
        var billingA = new BillingService(contextA, tenantA, new ManualPaymentProvider(TimeProvider.System), new NullAudit(), TimeProvider.System, cacheHost.For(tenantA));
        var billingB = new BillingService(contextB, tenantB, new ManualPaymentProvider(TimeProvider.System), new NullAudit(), TimeProvider.System, cacheHost.For(tenantB));

        var first = await billingA.GetPlansAsync(CancellationToken.None);
        await SetFreeWebsitesAsync(contextA, 2);
        var fromB = await billingB.GetPlansAsync(CancellationToken.None);

        Assert.Equal(first.Count, fromB.Count);
        Assert.Equal(1, fromB.Single(p => p.Code == "free").Limits[PlanLimit.Websites]);

        await cacheHost.For(tenantB).RemoveByTagAsync("billing:plans");
        Assert.Equal(2, (await billingA.GetPlansAsync(CancellationToken.None)).Single(p => p.Code == "free").Limits[PlanLimit.Websites]);
    }

    private static async Task<BillingDbContext> CreateContextAsync(Tenant tenant, string? databaseName = null)
    {
        var context = new BillingDbContext(
            new DbContextOptionsBuilder<BillingDbContext>().UseInMemoryDatabase(databaseName ?? Guid.NewGuid().ToString()).Options,
            tenant,
            EmptyDomainEventDispatcher.Instance);
        await context.Database.EnsureCreatedAsync();
        return context;
    }

    private static async Task SetFreeWebsitesAsync(BillingDbContext context, int websites)
    {
        var free = await context.Plans.SingleAsync(p => p.Id == BuiltInPlans.FreeId);
        context.Entry(free).Property(nameof(BillingPlan.Websites)).CurrentValue = websites;
        await context.SaveChangesAsync();
    }

    /// <summary>The production cache registration, memory only (no Redis).</summary>
    private sealed class CacheHost : IAsyncDisposable
    {
        private readonly ServiceProvider _provider;

        private CacheHost(ServiceProvider provider) => _provider = provider;

        public static CacheHost Create()
        {
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddBuildyCaching(new ConfigurationBuilder().Build());
            return new CacheHost(services.BuildServiceProvider());
        }

        public ICacheService For(ITenantContext tenant) =>
            ActivatorUtilities.CreateInstance<HybridCacheService>(_provider, tenant);

        public ValueTask DisposeAsync() => _provider.DisposeAsync();
    }

    private sealed class Tenant(Guid tenantId) : ITenantContext, ICurrentTenant
    {
        public Guid TenantId { get; } = tenantId;
        public bool IsResolved => true;
        Guid? ICurrentTenant.TenantId => TenantId;
    }

    private sealed class NullAudit : IAuditLogger
    {
        public Task LogAsync(AuditEntry entry, CancellationToken ct) => Task.CompletedTask;
    }
}
