using Buildy.BuildingBlocks.Application.Contracts;
using Buildy.BuildingBlocks.Domain.MultiTenancy;
using Buildy.BuildingBlocks.Domain.Security;
using Buildy.BuildingBlocks.Infrastructure.Events;
using Buildy.Modules.Billing.Application.Contracts;
using Buildy.Modules.Billing.Application.Contracts.Admin;
using Buildy.Modules.Billing.Domain.Payments;
using Buildy.Modules.Billing.Domain.Subscriptions;
using Buildy.Modules.Billing.Infrastructure.Payments;
using Buildy.Modules.Billing.Infrastructure.Persistence;
using Buildy.Modules.Billing.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Buildy.Modules.Billing.Persistence.Tests;

/// <summary>SA-06: platform administration of subscriptions and manual payments.</summary>
public sealed class BillingAdminServiceTests
{
    private const string Permission = "platform.billing.payments.confirm";
    private readonly string _database = Guid.NewGuid().ToString();
    private readonly ManualClock _clock = new(new DateTimeOffset(2026, 12, 7, 12, 0, 0, TimeSpan.Zero));
    private readonly CapturingAuditLogger _audit = new();
    private readonly BillingAdminActor _actor = new(Guid.NewGuid(), Permission, "Transferencia verificada en el banco", "corr-1");

    [Fact]
    public async Task Confirming_a_pending_payment_applies_the_paid_plan_only_to_the_target_tenant_and_is_idempotent()
    {
        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();
        var paymentA = await RequestPaidPlanAsync(tenantA, "pro");
        await RequestPaidPlanAsync(tenantB, "business");
        var admin = CreateAdmin();

        // Pending: the paid limits are not granted yet.
        Assert.Equal(1, (await CheckWebsitesAsync(tenantA)).Max);

        var confirmed = await admin.ConfirmPaymentAsync(tenantA, paymentA, _actor, CancellationToken.None);

        Assert.True(confirmed.IsSuccess);
        Assert.True(confirmed.Value!.Changed);
        Assert.Equal(PaymentStatus.Confirmed, confirmed.Value.Payment.Status);
        Assert.Equal("pro", confirmed.Value.Subscription.PlanCode);
        Assert.True((await CheckWebsitesAsync(tenantA)).Max > 1);
        Assert.Equal(1, (await CheckWebsitesAsync(tenantB)).Max); // the other tenant is untouched

        var repeated = await admin.ConfirmPaymentAsync(tenantA, paymentA, _actor, CancellationToken.None);
        Assert.True(repeated.IsSuccess);
        Assert.False(repeated.Value!.Changed);
        Assert.Equal(confirmed.Value.Subscription.CurrentPeriodEnd, repeated.Value.Subscription.CurrentPeriodEnd);
    }

    [Fact]
    public async Task Every_admin_action_is_audited_with_actor_permission_reason_and_target_tenant()
    {
        var tenant = Guid.NewGuid();
        var payment = await RequestPaidPlanAsync(tenant, "pro");
        _audit.Entries.Clear();

        await CreateAdmin().ConfirmPaymentAsync(tenant, payment, _actor, CancellationToken.None);

        var entry = Assert.Single(_audit.Entries, item => item.Action == BillingAdminAuditActions.PaymentConfirmed);
        Assert.Equal("applied", entry.Metadata!["outcome"]);
        Assert.Equal(tenant.ToString(), entry.Metadata["targetTenantId"]);
        Assert.Equal(_actor.UserId.ToString(), entry.Metadata["actorUserId"]);
        Assert.Equal(Permission, entry.Metadata["permission"]);
        Assert.Equal(_actor.Reason, entry.Metadata["reason"]);
        Assert.Equal("corr-1", entry.Metadata["correlationId"]);
        // The plan change written by the tenant Billing rules carries the same admin context.
        var planChanged = Assert.Single(_audit.Entries, item => item.Action == AuditActions.PlanChanged);
        Assert.Equal(tenant.ToString(), planChanged.Metadata!["targetTenantId"]);
        Assert.Equal("platform-admin", planChanged.Metadata["source"]);
        // Nothing sensitive: no payment instructions in the audit trail.
        Assert.DoesNotContain(_audit.Entries.SelectMany(item => item.Metadata!.Values), value => value.Contains("indica el código", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Rejecting_cancels_the_payment_and_the_pending_change_and_blocks_a_later_confirmation()
    {
        var tenant = Guid.NewGuid();
        var payment = await RequestPaidPlanAsync(tenant, "pro");
        var admin = CreateAdmin();

        var rejected = await admin.RejectPaymentAsync(tenant, payment, _actor, CancellationToken.None);

        Assert.True(rejected.IsSuccess);
        Assert.Equal(PaymentStatus.Cancelled, rejected.Value!.Payment.Status);
        Assert.Equal("free", rejected.Value.Subscription.PlanCode);
        Assert.Null(rejected.Value.Subscription.PendingPlanCode);
        Assert.Equal(1, (await CheckWebsitesAsync(tenant)).Max);

        Assert.False((await admin.RejectPaymentAsync(tenant, payment, _actor, CancellationToken.None)).Value!.Changed);
        var confirm = await admin.ConfirmPaymentAsync(tenant, payment, _actor, CancellationToken.None);
        Assert.Equal(BillingAdminErrors.PaymentCancelled, confirm.Error);
        Assert.Contains(_audit.Entries, item => item.Action == BillingAdminAuditActions.PaymentConfirmed && item.Metadata!["outcome"] == "failed");
    }

    [Fact]
    public async Task A_confirmed_payment_cannot_be_rejected()
    {
        var tenant = Guid.NewGuid();
        var payment = await RequestPaidPlanAsync(tenant, "pro");
        var admin = CreateAdmin();
        await admin.ConfirmPaymentAsync(tenant, payment, _actor, CancellationToken.None);

        var rejected = await admin.RejectPaymentAsync(tenant, payment, _actor, CancellationToken.None);

        Assert.Equal(BillingAdminErrors.PaymentAlreadyConfirmed, rejected.Error);
        Assert.Equal("pro", (await admin.GetTenantAsync(tenant, CancellationToken.None)).EffectivePlanCode);
    }

    [Fact]
    public async Task A_payment_reference_of_another_tenant_is_not_found_and_changes_nothing()
    {
        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();
        var paymentA = await RequestPaidPlanAsync(tenantA, "pro");
        await RequestPaidPlanAsync(tenantB, "pro");

        var result = await CreateAdmin().ConfirmPaymentAsync(tenantB, paymentA, _actor, CancellationToken.None);

        Assert.Equal(BillingErrors.PaymentNotFound, result.Error);
        var payments = await CreateAdmin().SearchPaymentsAsync(new BillingPaymentQuery(Reference: paymentA), CancellationToken.None);
        Assert.Equal(PaymentStatus.Pending, Assert.Single(payments.Items).Status);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("ok")]
    public async Task Actions_without_a_reason_are_refused(string reason)
    {
        var tenant = Guid.NewGuid();
        var payment = await RequestPaidPlanAsync(tenant, "pro");
        var actor = _actor with { Reason = reason };
        var admin = CreateAdmin();

        Assert.Equal(BillingAdminErrors.ReasonRequired, (await admin.ConfirmPaymentAsync(tenant, payment, actor, CancellationToken.None)).Error);
        Assert.Equal(BillingAdminErrors.ReasonRequired, (await admin.ChangePlanAsync(tenant, "free", actor, CancellationToken.None)).Error);
        Assert.Equal(BillingAdminErrors.ReasonRequired, (await admin.CancelAtPeriodEndAsync(tenant, actor, CancellationToken.None)).Error);
        Assert.Equal(PaymentStatus.Pending, (await admin.GetTenantAsync(tenant, CancellationToken.None)).RecentPayments[0].Status);
    }

    [Fact]
    public async Task An_admin_plan_change_to_a_paid_plan_waits_for_payment_like_the_tenant_flow()
    {
        var tenant = Guid.NewGuid();
        await TenantService(tenant).ChangePlanAsync("free", CancellationToken.None); // the tenant used Billing
        var admin = CreateAdmin();

        var change = await admin.ChangePlanAsync(tenant, "business", _actor, CancellationToken.None);

        Assert.True(change.IsSuccess);
        Assert.NotNull(change.Value!.Payment);
        Assert.Equal("free", change.Value.Subscription.PlanCode);
        Assert.Equal("business", change.Value.Subscription.PendingPlanCode);
        Assert.Equal(1, (await CheckWebsitesAsync(tenant)).Max);
        Assert.Equal(BillingErrors.PaymentAlreadyPending, (await admin.ChangePlanAsync(tenant, "pro", _actor, CancellationToken.None)).Error);
        Assert.Contains(_audit.Entries, item => item.Action == BillingAdminAuditActions.PlanChangeRequested && item.Metadata!["status"] == "pending_payment");
    }

    [Fact]
    public async Task Cancellation_is_scheduled_at_period_end_and_keeps_the_paid_plan()
    {
        var tenant = Guid.NewGuid();
        var payment = await RequestPaidPlanAsync(tenant, "pro");
        var admin = CreateAdmin();
        await admin.ConfirmPaymentAsync(tenant, payment, _actor, CancellationToken.None);

        var cancelled = await admin.CancelAtPeriodEndAsync(tenant, _actor, CancellationToken.None);

        Assert.True(cancelled.IsSuccess);
        Assert.True(cancelled.Value!.CancelAtPeriodEnd);
        Assert.Equal("pro", cancelled.Value.PlanCode);
        Assert.True((await CheckWebsitesAsync(tenant)).Max > 1);
    }

    [Fact]
    public async Task A_tenant_without_subscription_is_implicitly_free_and_cannot_be_changed_by_the_panel()
    {
        var tenant = Guid.NewGuid();
        var admin = CreateAdmin();

        var detail = await admin.GetTenantAsync(tenant, CancellationToken.None);
        Assert.Null(detail.Subscription);
        Assert.Equal("free", detail.EffectivePlanCode);
        Assert.Equal(1, detail.Limits[PlanLimit.Websites]);

        Assert.Equal(BillingAdminErrors.SubscriptionNotFound, (await admin.ChangePlanAsync(tenant, "pro", _actor, CancellationToken.None)).Error);
        Assert.Equal(BillingAdminErrors.SubscriptionNotFound, (await admin.CancelAtPeriodEndAsync(tenant, _actor, CancellationToken.None)).Error);
        Assert.Empty((await admin.SearchSubscriptionsAsync(new BillingSubscriptionQuery(TenantId: tenant), CancellationToken.None)).Items);
    }

    [Fact]
    public async Task An_expired_pending_payment_is_flagged_and_cannot_be_confirmed()
    {
        var tenant = Guid.NewGuid();
        var payment = await RequestPaidPlanAsync(tenant, "pro");
        _clock.Advance(TimeSpan.FromDays(8)); // manual payments are due in 7 days
        var admin = CreateAdmin();

        var row = Assert.Single((await admin.SearchPaymentsAsync(new BillingPaymentQuery(TenantId: tenant), CancellationToken.None)).Items);
        Assert.Equal(PaymentStatus.Pending, row.Status);
        Assert.True(row.IsExpired);

        var confirm = await admin.ConfirmPaymentAsync(tenant, payment, _actor, CancellationToken.None);
        Assert.Equal(BillingErrors.PaymentNotPending, confirm.Error);
        Assert.Equal(1, (await CheckWebsitesAsync(tenant)).Max);
    }

    [Fact]
    public async Task Lists_cross_tenants_with_filters_and_bounded_pages()
    {
        var pendingTenant = Guid.NewGuid();
        var confirmedTenant = Guid.NewGuid();
        await RequestPaidPlanAsync(pendingTenant, "pro");
        var payment = await RequestPaidPlanAsync(confirmedTenant, "business");
        var admin = CreateAdmin();
        await admin.ConfirmPaymentAsync(confirmedTenant, payment, _actor, CancellationToken.None);

        var all = await admin.SearchSubscriptionsAsync(new BillingSubscriptionQuery(PageSize: 1000), CancellationToken.None);
        Assert.Equal(2, all.Total);
        Assert.Equal(100, all.PageSize);

        var pending = await admin.SearchSubscriptionsAsync(new BillingSubscriptionQuery(HasPendingPayment: true), CancellationToken.None);
        var pendingRow = Assert.Single(pending.Items);
        Assert.Equal(pendingTenant, pendingRow.TenantId);
        Assert.Equal("pro", pendingRow.PendingPlanCode);

        var business = await admin.SearchSubscriptionsAsync(new BillingSubscriptionQuery(PlanCode: "BUSINESS", Status: SubscriptionStatus.Active), CancellationToken.None);
        Assert.Equal(confirmedTenant, Assert.Single(business.Items).TenantId);

        var confirmed = await admin.SearchPaymentsAsync(new BillingPaymentQuery(Status: PaymentStatus.Confirmed), CancellationToken.None);
        Assert.Equal(confirmedTenant, Assert.Single(confirmed.Items).TenantId);

        var firstPage = await admin.SearchPaymentsAsync(new BillingPaymentQuery(PageSize: 1), CancellationToken.None);
        var secondPage = await admin.SearchPaymentsAsync(new BillingPaymentQuery(Page: 2, PageSize: 1), CancellationToken.None);
        Assert.Equal(2, firstPage.Total);
        Assert.NotEqual(firstPage.Items[0].PaymentId, secondPage.Items[0].PaymentId);
    }

    [Fact]
    public async Task The_directory_reader_returns_the_plan_in_force_never_a_pending_change()
    {
        var tenant = Guid.NewGuid();
        var reader = new BillingTenantSubscriptionSummaryReader(CreateContext(new PlatformScope()));
        Assert.Null(await reader.GetAsync(tenant));

        var payment = await RequestPaidPlanAsync(tenant, "pro");
        var pending = await reader.GetAsync(tenant);
        Assert.Equal("free", pending!.PlanCode);
        Assert.Equal("Active", pending.Status);

        await CreateAdmin().ConfirmPaymentAsync(tenant, payment, _actor, CancellationToken.None);
        var confirmed = await new BillingTenantSubscriptionSummaryReader(CreateContext(new PlatformScope())).GetAsync(tenant);
        Assert.Equal("pro", confirmed!.PlanCode);
        Assert.NotNull(confirmed.CurrentPeriodEndUtc);
    }

    // ---------------------------------------------------------------------------------------------

    private async Task<string> RequestPaidPlanAsync(Guid tenant, string planCode)
    {
        var result = await TenantService(tenant).ChangePlanAsync(planCode, CancellationToken.None);
        Assert.True(result.IsSuccess);
        return result.Value!.Payment!.ProviderReference;
    }

    private Task<PlanCheckResult> CheckWebsitesAsync(Guid tenant)
    {
        var context = CreateContext(new TenantScope(tenant));
        return new PlanLimitService(context, new TenantScope(tenant), _clock).CheckAsync(PlanLimit.Websites, 2);
    }

    private BillingService TenantService(Guid tenant) =>
        new(CreateContext(new TenantScope(tenant)), new TenantScope(tenant), new ManualPaymentProvider(_clock), _audit, _clock);

    /// <summary>The admin service as the API builds it: an unscoped context (platform session) plus per-tenant contexts.</summary>
    private BillingAdminService CreateAdmin() =>
        new(CreateContext(new PlatformScope()), new TenantContexts(this), new ManualPaymentProvider(_clock), _audit, _clock);

    private BillingDbContext CreateContext(ICurrentTenant tenant)
    {
        var options = new DbContextOptionsBuilder<BillingDbContext>().UseInMemoryDatabase(_database).Options;
        var context = new BillingDbContext(options, tenant, EmptyDomainEventDispatcher.Instance);
        context.Database.EnsureCreated();
        return context;
    }

    private sealed class TenantContexts(BillingAdminServiceTests owner) : IBillingTenantDbContextFactory
    {
        public BillingDbContext Create(Guid tenantId) => owner.CreateContext(new TenantScope(tenantId));
    }

    private sealed class TenantScope(Guid tenantId) : ITenantContext, ICurrentTenant
    {
        public Guid TenantId { get; } = tenantId;

        public bool IsResolved => true;

        Guid? ICurrentTenant.TenantId => TenantId;
    }

    /// <summary>A platform session has no tenant: tenant-filtered queries return nothing.</summary>
    private sealed class PlatformScope : ICurrentTenant
    {
        public Guid? TenantId => null;
    }

    private sealed class ManualClock(DateTimeOffset now) : TimeProvider
    {
        private DateTimeOffset _now = now;

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan by) => _now += by;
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
