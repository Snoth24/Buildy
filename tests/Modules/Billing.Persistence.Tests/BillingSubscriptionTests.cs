using Buildy.BuildingBlocks.Application.Caching;
using Buildy.BuildingBlocks.Application.Contracts;
using Buildy.BuildingBlocks.Domain.MultiTenancy;
using Buildy.BuildingBlocks.Domain.Security;
using Buildy.BuildingBlocks.Infrastructure.Events;
using Buildy.Modules.Billing.Application.Contracts;
using Buildy.Modules.Billing.Domain.Payments;
using Buildy.Modules.Billing.Infrastructure.Payments;
using Buildy.Modules.Billing.Infrastructure.Persistence;
using Buildy.Modules.Billing.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Buildy.Modules.Billing.Persistence.Tests;

public sealed class BillingSubscriptionTests
{
    [Fact]
    public async Task Paid_plan_limits_apply_only_after_manual_payment_confirmation_and_are_audited()
    {
        var tenant = new TestBillingTenant(Guid.NewGuid());
        var databaseName = Guid.NewGuid().ToString();
        await using var context = CreateContext(databaseName, tenant);
        await context.Database.EnsureCreatedAsync();
        var auditLogger = new CapturingAuditLogger();
        var cacheService = new TestCacheService();
        var service = CreateBillingService(context, tenant, auditLogger, cacheService);
        var limitService = new PlanLimitService(context, tenant, TimeProvider.System, cacheService);

        var requested = await service.ChangePlanAsync("pro", CancellationToken.None);

        Assert.True(requested.IsSuccess);
        Assert.NotNull(requested.Value!.Payment);
        Assert.Equal(PaymentStatus.Pending, requested.Value.Payment.Status);
        Assert.Equal("free", requested.Value.Subscription.PlanCode);

        var freeLimit = await limitService.CheckAsync(PlanLimit.Websites, 2);
        Assert.False(freeLimit.Allowed);
        Assert.Equal(1, freeLimit.Max);

        var confirmed = await service.ConfirmManualPaymentAsync(
            requested.Value.Payment.ProviderReference,
            CancellationToken.None);

        Assert.True(confirmed.IsSuccess);
        Assert.Equal("pro", confirmed.Value!.PlanCode);
        var proLimit = await limitService.CheckAsync(PlanLimit.Websites, 5);
        Assert.True(proLimit.Allowed);
        Assert.Equal("plan.changed", AuditActions.PlanChanged);
        Assert.Contains(auditLogger.Entries, entry => entry.Action == "plan.changed");

        var oldPeriodEnd = confirmed.Value.CurrentPeriodEnd;
        var renewal = await service.RequestRenewalAsync(CancellationToken.None);
        Assert.True(renewal.IsSuccess);
        Assert.Equal(PaymentPurpose.Renewal, renewal.Value!.Purpose);

        var renewed = await service.ConfirmManualPaymentAsync(
            renewal.Value.ProviderReference,
            CancellationToken.None);
        Assert.True(renewed.IsSuccess);
        Assert.True(renewed.Value!.CurrentPeriodEnd > oldPeriodEnd);

        var cancellation = await service.CancelAtPeriodEndAsync(CancellationToken.None);
        Assert.True(cancellation.IsSuccess);
        Assert.True(cancellation.Value!.CancelAtPeriodEnd);
    }

    [Fact]
    public async Task Plan_limit_service_enforces_every_quota_for_free_pro_and_business()
    {
        var tenant = new TestBillingTenant(Guid.NewGuid());
        await using var context = CreateContext(Guid.NewGuid().ToString(), tenant);
        await context.Database.EnsureCreatedAsync();
        var service = CreateBillingService(context, tenant, new CapturingAuditLogger());
        IPlanLimitService limits = new PlanLimitService(context, tenant, TimeProvider.System);
        var expectedPlans = new[]
        {
            (
                Code: "free",
                Limits: new[]
                {
                    (PlanLimit.Websites, 1),
                    (PlanLimit.PagesPerWebsite, 5),
                    (PlanLimit.StorageMb, 500),
                    (PlanLimit.CustomDomains, 0),
                    (PlanLimit.AiGenerationsPerMonth, 5),
                    (PlanLimit.LeadsPerMonth, 100),
                    (PlanLimit.ObjectsPerWebsite, 400)
                }),
            (
                Code: "pro",
                Limits: new[]
                {
                    (PlanLimit.Websites, 5),
                    (PlanLimit.PagesPerWebsite, 25),
                    (PlanLimit.StorageMb, 5_000),
                    (PlanLimit.CustomDomains, 1),
                    (PlanLimit.AiGenerationsPerMonth, 100),
                    (PlanLimit.LeadsPerMonth, 1_000)
                }),
            (
                Code: "business",
                Limits: new[]
                {
                    (PlanLimit.Websites, 25),
                    (PlanLimit.PagesPerWebsite, 100),
                    (PlanLimit.StorageMb, 25_000),
                    (PlanLimit.CustomDomains, 10),
                    (PlanLimit.AiGenerationsPerMonth, 500),
                    (PlanLimit.LeadsPerMonth, 10_000)
                })
        };

        foreach (var (code, expectedLimits) in expectedPlans)
        {
            if (code != "free")
            {
                var requested = await service.ChangePlanAsync(code, CancellationToken.None);
                Assert.True(requested.IsSuccess);
                Assert.NotNull(requested.Value!.Payment);

                var confirmed = await service.ConfirmManualPaymentAsync(
                    requested.Value.Payment!.ProviderReference,
                    CancellationToken.None);
                Assert.True(confirmed.IsSuccess);
                Assert.Equal(code, confirmed.Value!.PlanCode);
            }

            foreach (var (limit, maximum) in expectedLimits)
            {
                var withinLimit = await limits.CheckAsync(limit, maximum);
                var overLimit = await limits.CheckAsync(limit, maximum + 1);

                Assert.True(withinLimit.Allowed, $"{code} should allow {maximum} for {limit}.");
                Assert.Equal(maximum, withinLimit.Max);
                Assert.False(overLimit.Allowed, $"{code} should reject {maximum + 1} for {limit}.");
            }

            // ObjectsPerWebsite is configured for Free only; other plans have no value yet (not limited).
            var objects = await limits.CheckScopedAsync(PlanLimit.ObjectsPerWebsite, "website", 1_000_000);
            Assert.Equal(code != "free", objects.Allowed);
            Assert.Equal(code == "free" ? 400 : int.MaxValue, objects.Max);
            Assert.NotNull(objects.PlanName);
            var catalog = await service.GetPlansAsync(CancellationToken.None);
            Assert.Equal(
                code == "free",
                catalog.Single(plan => plan.Code == code).Limits.ContainsKey(PlanLimit.ObjectsPerWebsite));
        }
    }

    [Fact]
    public async Task Usage_is_isolated_by_tenant_and_pages_can_be_scoped_to_a_website()
    {
        var databaseName = Guid.NewGuid().ToString();
        var tenantA = new TestBillingTenant(Guid.NewGuid());
        var tenantB = new TestBillingTenant(Guid.NewGuid());
        await using (var setup = CreateContext(databaseName, tenantA))
        {
            await setup.Database.EnsureCreatedAsync();
        }

        await using (var contextA = CreateContext(databaseName, tenantA))
        {
            var limits = new PlanLimitService(contextA, tenantA, TimeProvider.System, new TestCacheService());
            await limits.RegisterUsageAsync(PlanLimit.AiGenerationsPerMonth, 3);
            await limits.RegisterScopedUsageAsync(
                PlanLimit.PagesPerWebsite,
                "website-a",
                5);

            var pageLimit = await limits.CheckScopedAsync(
                PlanLimit.PagesPerWebsite,
                "website-a",
                1);
            Assert.False(pageLimit.Allowed);
            Assert.Equal(5, pageLimit.Current);
        }

        await using (var contextB = CreateContext(databaseName, tenantB))
        {
            var limits = new PlanLimitService(contextB, tenantB, TimeProvider.System, new TestCacheService());
            var usage = await limits.CheckAsync(PlanLimit.AiGenerationsPerMonth, 5);
            var websitePages = await limits.CheckScopedAsync(
                PlanLimit.PagesPerWebsite,
                "website-a",
                5);

            Assert.Equal(0, usage.Current);
            Assert.True(usage.Allowed);
            Assert.Equal(0, websitePages.Current);
            Assert.True(websitePages.Allowed);
        }
    }

    [Fact]
    public async Task Selecting_free_cancels_a_pending_upgrade_and_cannot_be_settled_later()
    {
        var tenant = new TestBillingTenant(Guid.NewGuid());
        await using var context = CreateContext(Guid.NewGuid().ToString(), tenant);
        await context.Database.EnsureCreatedAsync();
        var service = CreateBillingService(context, tenant, new CapturingAuditLogger());

        var freeSelection = await service.ChangePlanAsync("free", CancellationToken.None);
        Assert.True(freeSelection.IsSuccess);
        Assert.Equal(1, await context.Subscriptions.CountAsync());

        var paidRequest = await service.ChangePlanAsync("pro", CancellationToken.None);
        Assert.True(paidRequest.IsSuccess);
        var reference = paidRequest.Value!.Payment!.ProviderReference;

        var downgrade = await service.ChangePlanAsync("free", CancellationToken.None);

        Assert.True(downgrade.IsSuccess);
        Assert.Equal("free", downgrade.Value!.Subscription.PlanCode);
        Assert.Null(downgrade.Value.Subscription.PendingPaymentReference);
        var lateSettlement = await service.ConfirmManualPaymentAsync(reference, CancellationToken.None);
        Assert.True(lateSettlement.IsFailure);
    }

    private static BillingDbContext CreateContext(string databaseName, TestBillingTenant tenant)
    {
        var options = new DbContextOptionsBuilder<BillingDbContext>()
            .UseInMemoryDatabase(databaseName)
            .Options;

        return new BillingDbContext(options, tenant, EmptyDomainEventDispatcher.Instance);
    }

    private static BillingService CreateBillingService(
        BillingDbContext context,
        TestBillingTenant tenant,
        CapturingAuditLogger auditLogger,
        ICacheService? cacheService = null) =>
        new(
            context,
            tenant,
            new ManualPaymentProvider(TimeProvider.System),
            auditLogger,
            TimeProvider.System,
            cacheService ?? new TestCacheService());

    private sealed class TestCacheService : ICacheService
    {
        private readonly Dictionary<string, CacheEntry> _entries = new(StringComparer.Ordinal);

        public async Task<T> GetOrCreateAsync<T>(
            string key,
            Func<CancellationToken, ValueTask<T>> factory,
            CacheOptions? options = null,
            IEnumerable<string>? tags = null,
            CancellationToken ct = default)
        {
            if (_entries.TryGetValue(key, out var cached))
            {
                return (T)cached.Value!;
            }

            var value = await factory(ct);
            _entries[key] = new CacheEntry(value, tags?.ToHashSet(StringComparer.Ordinal) ?? []);
            return value;
        }

        public Task RemoveAsync(string key, CancellationToken ct = default)
        {
            _entries.Remove(key);
            return Task.CompletedTask;
        }

        public Task RemoveByTagAsync(string tag, CancellationToken ct = default)
        {
            foreach (var key in _entries
                         .Where(item => item.Value.Tags.Contains(tag))
                         .Select(item => item.Key)
                         .ToArray())
            {
                _entries.Remove(key);
            }

            return Task.CompletedTask;
        }

        private sealed record CacheEntry(object? Value, HashSet<string> Tags);
    }

    private sealed class TestBillingTenant(Guid tenantId) : ITenantContext, ICurrentTenant
    {
        public Guid TenantId { get; } = tenantId;

        public bool IsResolved => true;

        Guid? ICurrentTenant.TenantId => TenantId;
    }

    private sealed class CapturingAuditLogger : IAuditLogger
    {
        public List<AuditEntry> Entries { get; } = [];

        public Task LogAsync(AuditEntry entry, CancellationToken ct)
        {
            Entries.Add(entry);
            return Task.CompletedTask;
        }
    }
}
