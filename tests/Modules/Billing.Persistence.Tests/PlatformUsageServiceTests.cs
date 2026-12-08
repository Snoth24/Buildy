using Buildy.BuildingBlocks.Application.Contracts;
using Buildy.BuildingBlocks.Domain.MultiTenancy;
using Buildy.BuildingBlocks.Domain.Security;
using Buildy.BuildingBlocks.Infrastructure.Events;
using Buildy.Modules.Billing.Application.Contracts.Admin;
using Buildy.Modules.Billing.Infrastructure.Payments;
using Buildy.Modules.Billing.Infrastructure.Persistence;
using Buildy.Modules.Billing.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Buildy.Modules.Billing.Persistence.Tests;

/// <summary>SA-07: platform usage dashboard and quota alerts from Billing's persisted data.</summary>
public sealed class PlatformUsageServiceTests
{
    private readonly string _database = Guid.NewGuid().ToString();
    private readonly ManualClock _clock = new(new DateTimeOffset(2026, 11, 20, 12, 0, 0, TimeSpan.Zero));
    private readonly BillingAdminActor _actor = new(Guid.NewGuid(), "platform.billing.payments.confirm", "Pago verificado", null);

    private readonly Guid _atLimit = Guid.NewGuid();   // Free, no subscription row: 1/1 website
    private readonly Guid _near = Guid.NewGuid();      // Free: 4/5 pages on one website
    private readonly Guid _pro = Guid.NewGuid();       // Pro: plenty of room
    private readonly Guid _over = Guid.NewGuid();      // 3 websites, downgraded to Free (1)

    [Fact]
    public async Task Overview_counts_plans_states_and_current_period_totals_from_billing_data()
    {
        await SeedAsync();

        var overview = await Service().GetOverviewAsync(CancellationToken.None);

        // _near (Free with a pending change), _pro and _over have a subscription row; _atLimit has none.
        Assert.Equal(3, overview.TenantsWithSubscription);
        Assert.Equal(1, overview.TenantsByPlan.Single(item => item.PlanCode == "pro").Tenants);
        Assert.Equal(2, overview.TenantsByPlan.Single(item => item.PlanCode == "free").Tenants);
        Assert.Equal(0, overview.TenantsByPlan.Single(item => item.PlanCode == "business").Tenants);
        Assert.Equal(1, overview.PendingPayments); // _near asked for Pro and has not paid
        Assert.Equal(4, overview.TenantsWithUsage);
        Assert.Equal(1, overview.TenantsNearLimit);
        Assert.Equal(1, overview.TenantsAtLimit);
        Assert.Equal(1, overview.TenantsOverLimit);

        Assert.Equal(1 + 1 + 3, Total(overview, PlanLimit.Websites)); // _atLimit, _pro, _over
        Assert.Equal(4 + 2, Total(overview, PlanLimit.PagesPerWebsite)); // both websites of _near
        Assert.Equal(7, Total(overview, PlanLimit.AiGenerationsPerMonth)); // last month's 9 are not counted
        Assert.True(overview.Totals.Single(item => item.Limit == PlanLimit.AiGenerationsPerMonth).Monthly);
    }

    [Fact]
    public async Task Tenants_are_listed_worst_first_with_each_quota_against_the_plan_in_force()
    {
        await SeedAsync();

        var page = await Service().SearchTenantsAsync(new TenantUsageQuery(), CancellationToken.None);

        Assert.Equal(4, page.Total);
        Assert.Equal([_over, _atLimit, _near, _pro], page.Items.Select(item => item.TenantId));
        Assert.Equal([QuotaState.Over, QuotaState.AtLimit, QuotaState.Near, QuotaState.Ok], page.Items.Select(item => item.WorstState));

        var over = page.Items[0];
        Assert.Equal("free", over.PlanCode); // downgraded: the content stays, the plan is Free
        var websites = over.Quotas.Single(item => item.Limit == PlanLimit.Websites);
        Assert.Equal((3, 1, 300), (websites.Used, websites.Max!.Value, websites.Percent));

        var near = page.Items[2];
        var pages = near.Quotas.Single(item => item.Limit == PlanLimit.PagesPerWebsite);
        Assert.Equal(4, pages.Used); // the fullest website, not the sum
        Assert.Equal(QuotaState.Near, pages.State);
        Assert.Equal("free", near.PlanCode); // a pending Pro payment grants nothing

        var pro = page.Items[3];
        Assert.Equal("pro", pro.PlanCode);
        Assert.Equal(7, pro.Quotas.Single(item => item.Limit == PlanLimit.AiGenerationsPerMonth).Used);
    }

    [Fact]
    public async Task Filters_and_paging_are_applied_in_the_query()
    {
        await SeedAsync();
        var service = Service();

        var alerts = await service.SearchTenantsAsync(new TenantUsageQuery(MinState: QuotaState.Near), CancellationToken.None);
        Assert.Equal(3, alerts.Total);

        var reached = await service.SearchTenantsAsync(new TenantUsageQuery(MinState: QuotaState.AtLimit), CancellationToken.None);
        Assert.Equal([_over, _atLimit], reached.Items.Select(item => item.TenantId));

        var proOnly = await service.SearchTenantsAsync(new TenantUsageQuery(PlanCode: "PRO"), CancellationToken.None);
        Assert.Equal(_pro, Assert.Single(proOnly.Items).TenantId);

        var pagesOnly = await service.SearchTenantsAsync(new TenantUsageQuery(Limit: PlanLimit.PagesPerWebsite), CancellationToken.None);
        var row = Assert.Single(pagesOnly.Items);
        Assert.Equal(_near, row.TenantId);

        var one = await service.SearchTenantsAsync(new TenantUsageQuery(TenantId: _pro), CancellationToken.None);
        Assert.Equal(_pro, Assert.Single(one.Items).TenantId);

        var second = await service.SearchTenantsAsync(new TenantUsageQuery(Page: 2, PageSize: 1), CancellationToken.None);
        Assert.Equal(4, second.Total);
        Assert.Equal(_atLimit, Assert.Single(second.Items).TenantId);
        Assert.Equal(100, (await service.SearchTenantsAsync(new TenantUsageQuery(PageSize: 5000), CancellationToken.None)).PageSize);
    }

    [Fact]
    public async Task An_empty_platform_has_zero_figures()
    {
        var service = Service();
        var overview = await service.GetOverviewAsync(CancellationToken.None);

        Assert.Equal(0, overview.TenantsWithSubscription);
        Assert.All(overview.Totals, item => Assert.Equal(0, item.Total));
        Assert.Empty((await service.SearchTenantsAsync(new TenantUsageQuery(), CancellationToken.None)).Items);
    }

    [Fact]
    public void The_aggregations_translate_to_sql_server()
    {
        var options = new DbContextOptionsBuilder<BillingDbContext>()
            .UseSqlServer("Server=unused;Database=unused;Trusted_Connection=True")
            .Options;
        using var context = new BillingDbContext(options, new PlatformScope(), EmptyDomainEventDispatcher.Instance);
        var now = _clock.GetUtcNow();
        var rows = PlatformUsageService.QuotaRows(context, now);

        // ToQueryString throws when a query cannot be translated (no client evaluation).
        var page = PlatformUsageService.TenantWorst(rows.Where(item => item.PlanCode == "free"))
            .Where(item => item.WorstRank >= 1)
            .OrderByDescending(item => item.WorstRank)
            .ThenByDescending(item => item.WorstPercent)
            .Skip(25)
            .Take(25)
            .ToQueryString();
        Assert.Contains("GROUP BY", page);
        Assert.DoesNotContain("TenantId] = @", page.Split("GROUP BY")[0]); // no tenant filter: cross-tenant on purpose

        Assert.NotEmpty(PlatformUsageService.TenantWorst(rows).GroupBy(item => item.WorstRank).Select(g => new { g.Key, Count = g.Count() }).ToQueryString());
        Assert.NotEmpty(PlatformUsageService.CurrentUsages(context, now).GroupBy(item => item.LimitCode).Select(g => g.Sum(item => (long)item.Amount)).ToQueryString());
    }

    // ---------------------------------------------------------------------------------------------

    private async Task SeedAsync()
    {
        // _atLimit: never used Billing (implicit Free); one website = the Free maximum.
        await Limits(_atLimit).RegisterUsageAsync(PlanLimit.Websites, 1);

        // _near: Free; 4 of 5 pages on one website, 2 on another; asked for Pro without paying.
        await Limits(_near).RegisterScopedUsageAsync(PlanLimit.PagesPerWebsite, "site-a", 4);
        await Limits(_near).RegisterScopedUsageAsync(PlanLimit.PagesPerWebsite, "site-b", 2);
        await Tenant(_near).ChangePlanAsync("pro", CancellationToken.None);

        // _pro: confirmed Pro; AI used last month (9) and this month (7).
        await ConfirmPaidPlanAsync(_pro, "pro");
        await Limits(_pro).RegisterUsageAsync(PlanLimit.Websites, 1);
        _clock.Set(new DateTimeOffset(2026, 10, 28, 9, 0, 0, TimeSpan.Zero));
        await Limits(_pro).RegisterUsageAsync(PlanLimit.AiGenerationsPerMonth, 9);
        _clock.Set(new DateTimeOffset(2026, 11, 20, 12, 0, 0, TimeSpan.Zero));
        await Limits(_pro).RegisterUsageAsync(PlanLimit.AiGenerationsPerMonth, 7);

        // _over: 3 websites on Pro, then back to Free (1 website): content stays, over the limit.
        await ConfirmPaidPlanAsync(_over, "pro");
        await Limits(_over).RegisterUsageAsync(PlanLimit.Websites, 3);
        var downgrade = await Tenant(_over).ChangePlanAsync("free", CancellationToken.None);
        Assert.Equal("free", downgrade.Value!.Subscription.PlanCode);
    }

    private async Task ConfirmPaidPlanAsync(Guid tenant, string plan)
    {
        var change = await Tenant(tenant).ChangePlanAsync(plan, CancellationToken.None);
        var admin = new BillingAdminService(
            CreateContext(new PlatformScope()), new TenantContexts(this), new ManualPaymentProvider(_clock), new NullAudit(), _clock);
        var confirmed = await admin.ConfirmPaymentAsync(tenant, change.Value!.Payment!.ProviderReference, _actor, CancellationToken.None);
        Assert.True(confirmed.IsSuccess);
    }

    private static long Total(PlatformUsageOverview overview, PlanLimit limit) =>
        overview.Totals.Single(item => item.Limit == limit).Total;

    private PlatformUsageService Service() => new(CreateContext(new PlatformScope()), _clock);

    private PlanLimitService Limits(Guid tenant) => new(CreateContext(new TenantScope(tenant)), new TenantScope(tenant), _clock);

    private BillingService Tenant(Guid tenant) =>
        new(CreateContext(new TenantScope(tenant)), new TenantScope(tenant), new ManualPaymentProvider(_clock), new NullAudit(), _clock);

    private BillingDbContext CreateContext(ICurrentTenant tenant)
    {
        var options = new DbContextOptionsBuilder<BillingDbContext>().UseInMemoryDatabase(_database).Options;
        var context = new BillingDbContext(options, tenant, EmptyDomainEventDispatcher.Instance);
        context.Database.EnsureCreated();
        return context;
    }

    private sealed class TenantContexts(PlatformUsageServiceTests owner) : IBillingTenantDbContextFactory
    {
        public BillingDbContext Create(Guid tenantId) => owner.CreateContext(new TenantScope(tenantId));
    }

    private sealed class TenantScope(Guid tenantId) : ITenantContext, ICurrentTenant
    {
        public Guid TenantId { get; } = tenantId;

        public bool IsResolved => true;

        Guid? ICurrentTenant.TenantId => TenantId;
    }

    private sealed class PlatformScope : ICurrentTenant
    {
        public Guid? TenantId => null;
    }

    private sealed class ManualClock(DateTimeOffset now) : TimeProvider
    {
        private DateTimeOffset _now = now;

        public override DateTimeOffset GetUtcNow() => _now;

        public void Set(DateTimeOffset value) => _now = value;
    }

    private sealed class NullAudit : IAuditLogger
    {
        public Task LogAsync(AuditEntry entry, CancellationToken ct) => Task.CompletedTask;
    }
}
