using System.Data;
using System.Data.Common;
using Buildy.BuildingBlocks.Application.Caching;
using Buildy.BuildingBlocks.Application.Contracts;
using Buildy.BuildingBlocks.Domain.MultiTenancy;
using Buildy.BuildingBlocks.Domain.Security;
using Buildy.BuildingBlocks.SharedKernel.Domain;
using Buildy.Modules.Billing.Application.Contracts;
using Buildy.Modules.Billing.Application.Contracts.Admin;
using Buildy.Modules.Billing.Application.Payments;
using Buildy.Modules.Billing.Domain.Payments;
using Buildy.Modules.Billing.Domain.Plans;
using Buildy.Modules.Billing.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Buildy.Modules.Billing.Infrastructure.Services;

/// <summary>Creates a BillingDbContext whose tenant filter is fixed to one tenant.</summary>
public interface IBillingTenantDbContextFactory
{
    BillingDbContext Create(Guid tenantId);
}

/// <summary>Audit actions of platform billing administration.</summary>
public static class BillingAdminAuditActions
{
    public const string PaymentConfirmed = "billing.admin.payment_confirmed";
    public const string PaymentRejected = "billing.admin.payment_rejected";
    public const string PlanChangeRequested = "billing.admin.plan_change_requested";
    public const string CancellationScheduled = "billing.admin.cancellation_scheduled";
}

/// <summary>
/// SA-06. Cross-tenant reads use IgnoreQueryFilters only in the queries below, and always
/// project to admin rows (no payment instructions, no secrets). Every action names the
/// target tenant and runs <see cref="BillingService"/> on a context filtered to that tenant,
/// so the tenant rules (pending payment before paid limits, one pending change) still apply.
/// </summary>
public sealed class BillingAdminService(
    BillingDbContext dbContext,
    IBillingTenantDbContextFactory tenantContexts,
    IPaymentProvider paymentProvider,
    IAuditLogger auditLogger,
    TimeProvider timeProvider,
    ICacheService? cache = null) : IBillingAdminService
{
    public const int MaxPageSize = 100;
    private const int RecentPayments = 20;

    public async Task<BillingAdminPage<BillingSubscriptionRow>> SearchSubscriptionsAsync(
        BillingSubscriptionQuery query,
        CancellationToken cancellationToken)
    {
        var (page, size) = Paging(query.Page, query.PageSize);
        var subscriptions = dbContext.Subscriptions.IgnoreQueryFilters().AsNoTracking();
        if (query.TenantId is Guid tenantId)
        {
            subscriptions = subscriptions.Where(item => item.TenantId == tenantId);
        }

        if (query.Status is { } status)
        {
            subscriptions = subscriptions.Where(item => item.Status == status);
        }

        if (query.HasPendingPayment is bool pending)
        {
            subscriptions = pending
                ? subscriptions.Where(item => item.PendingPaymentReference != null)
                : subscriptions.Where(item => item.PendingPaymentReference == null);
        }

        var rows =
            from subscription in subscriptions
            join plan in dbContext.Plans.AsNoTracking() on subscription.PlanId equals plan.Id
            join pendingPlan in dbContext.Plans.AsNoTracking() on subscription.PendingPlanId equals pendingPlan.Id into pendingPlans
            from pendingPlan in pendingPlans.DefaultIfEmpty()
            select new { subscription, plan, PendingPlanCode = pendingPlan == null ? null : pendingPlan.Code };

        if (!string.IsNullOrWhiteSpace(query.PlanCode))
        {
            var planCode = query.PlanCode.Trim().ToLowerInvariant();
            rows = rows.Where(item => item.plan.Code == planCode);
        }

        var total = await rows.CountAsync(cancellationToken);
        var items = await rows
            .OrderByDescending(item => item.subscription.UpdatedAt)
            .ThenBy(item => item.subscription.Id)
            .Skip((page - 1) * size)
            .Take(size)
            .Select(item => new BillingSubscriptionRow(
                item.subscription.Id,
                item.subscription.TenantId,
                item.plan.Code,
                item.plan.Name,
                item.subscription.Status,
                item.subscription.CurrentPeriodStart,
                item.subscription.CurrentPeriodEnd,
                item.subscription.CancelAtPeriodEnd,
                item.PendingPlanCode,
                item.subscription.PendingPaymentReference,
                item.subscription.UpdatedAt))
            .ToListAsync(cancellationToken);

        return new BillingAdminPage<BillingSubscriptionRow>(items, page, size, total);
    }

    public async Task<BillingAdminPage<BillingPaymentRow>> SearchPaymentsAsync(
        BillingPaymentQuery query,
        CancellationToken cancellationToken)
    {
        var (page, size) = Paging(query.Page, query.PageSize);
        var payments = dbContext.Payments.IgnoreQueryFilters().AsNoTracking();
        if (query.Status is { } status)
        {
            payments = payments.Where(item => item.Status == status);
        }

        if (query.TenantId is Guid tenantId)
        {
            payments = payments.Where(item => item.TenantId == tenantId);
        }

        if (!string.IsNullOrWhiteSpace(query.Reference))
        {
            var reference = query.Reference.Trim();
            payments = payments.Where(item => item.ProviderReference == reference);
        }

        var total = await payments.CountAsync(cancellationToken);
        var items = await ProjectPayments(payments
                .OrderByDescending(item => item.CreatedAt)
                .ThenBy(item => item.Id)
                .Skip((page - 1) * size)
                .Take(size))
            .ToListAsync(cancellationToken);

        return new BillingAdminPage<BillingPaymentRow>(WithExpiry(items), page, size, total);
    }

    public async Task<BillingTenantDetail> GetTenantAsync(Guid tenantId, CancellationToken cancellationToken)
    {
        var subscriptions = await SearchSubscriptionsAsync(
            new BillingSubscriptionQuery(TenantId: tenantId, PageSize: 1),
            cancellationToken);
        var subscription = subscriptions.Items.FirstOrDefault();
        var plans = dbContext.Plans.AsNoTracking();
        var plan = subscription is null
            ? await plans.SingleAsync(item => item.Id == BuiltInPlans.FreeId, cancellationToken)
            : await plans.SingleAsync(item => item.Code == subscription.PlanCode, cancellationToken);

        var payments = await ProjectPayments(dbContext.Payments.IgnoreQueryFilters().AsNoTracking()
                .Where(item => item.TenantId == tenantId)
                .OrderByDescending(item => item.CreatedAt)
                .Take(RecentPayments))
            .ToListAsync(cancellationToken);

        return new BillingTenantDetail(tenantId, subscription, plan.Code, BillingService.Limits(plan), WithExpiry(payments));
    }

    public Task<Result<BillingPaymentActionResult>> ConfirmPaymentAsync(
        Guid tenantId,
        string providerReference,
        BillingAdminActor actor,
        CancellationToken cancellationToken) =>
        PaymentActionAsync(tenantId, providerReference, actor, confirm: true, cancellationToken);

    public Task<Result<BillingPaymentActionResult>> RejectPaymentAsync(
        Guid tenantId,
        string providerReference,
        BillingAdminActor actor,
        CancellationToken cancellationToken) =>
        PaymentActionAsync(tenantId, providerReference, actor, confirm: false, cancellationToken);

    public async Task<Result<BillingChangeResult>> ChangePlanAsync(
        Guid tenantId,
        string planCode,
        BillingAdminActor actor,
        CancellationToken cancellationToken)
    {
        if (ValidateActor(actor) is { } invalid)
        {
            return Result<BillingChangeResult>.Failure(invalid);
        }

        if (string.IsNullOrWhiteSpace(planCode))
        {
            return Result<BillingChangeResult>.Failure(BillingErrors.PlanNotFound);
        }

        var audit = new Dictionary<string, string> { ["newPlan"] = planCode.Trim().ToLowerInvariant() };
        await using var scope = OpenTenant(tenantId, actor);
        if (!await scope.Context.Subscriptions.AnyAsync(cancellationToken))
        {
            await AuditAsync(BillingAdminAuditActions.PlanChangeRequested, tenantId, null, actor, BillingAdminErrors.SubscriptionNotFound, audit, cancellationToken);
            return Result<BillingChangeResult>.Failure(BillingAdminErrors.SubscriptionNotFound);
        }

        var result = await scope.Service.ChangePlanAsync(planCode, cancellationToken);
        audit["status"] = result.IsSuccess ? (result.Value!.Payment is null ? "applied" : "pending_payment") : "failed";
        await AuditAsync(
            BillingAdminAuditActions.PlanChangeRequested,
            tenantId,
            result.IsSuccess ? result.Value!.Subscription.Id.ToString() : null,
            actor,
            result.Error,
            audit,
            cancellationToken);
        return result;
    }

    public async Task<Result<BillingSubscriptionSummary>> CancelAtPeriodEndAsync(
        Guid tenantId,
        BillingAdminActor actor,
        CancellationToken cancellationToken)
    {
        if (ValidateActor(actor) is { } invalid)
        {
            return Result<BillingSubscriptionSummary>.Failure(invalid);
        }

        await using var scope = OpenTenant(tenantId, actor);
        var result = await scope.Service.CancelAtPeriodEndAsync(cancellationToken);
        if (result.IsFailure && result.Error == BillingErrors.SubscriptionNotRenewable &&
            !await scope.Context.Subscriptions.AnyAsync(cancellationToken))
        {
            result = Result<BillingSubscriptionSummary>.Failure(BillingAdminErrors.SubscriptionNotFound);
        }

        await AuditAsync(
            BillingAdminAuditActions.CancellationScheduled,
            tenantId,
            result.IsSuccess ? result.Value!.Id.ToString() : null,
            actor,
            result.Error,
            null,
            cancellationToken);
        return result;
    }

    private async Task<Result<BillingPaymentActionResult>> PaymentActionAsync(
        Guid tenantId,
        string providerReference,
        BillingAdminActor actor,
        bool confirm,
        CancellationToken cancellationToken)
    {
        var action = confirm ? BillingAdminAuditActions.PaymentConfirmed : BillingAdminAuditActions.PaymentRejected;
        if (ValidateActor(actor) is { } invalid)
        {
            return Result<BillingPaymentActionResult>.Failure(invalid);
        }

        if (string.IsNullOrWhiteSpace(providerReference))
        {
            return Result<BillingPaymentActionResult>.Failure(BillingErrors.PaymentNotFound);
        }

        var reference = providerReference.Trim();
        Result<BillingPaymentActionResult> result;
        try
        {
            result = await PaymentActionOnceAsync(tenantId, reference, actor, confirm, cancellationToken);
        }
        catch (Exception exception) when (exception is DbUpdateException or DbException)
        {
            // A concurrent confirmation/rejection won (serializable conflict): answer from the
            // stored state, so a repeated request is idempotent and never applies twice.
            result = await PaymentActionOnceAsync(tenantId, reference, actor, confirm, cancellationToken);
        }

        await AuditAsync(
            action,
            tenantId,
            result.IsSuccess ? result.Value!.Payment.PaymentId.ToString() : null,
            actor,
            result.Error,
            new Dictionary<string, string>
            {
                ["outcome"] = result.IsFailure ? "failed" : result.Value!.Changed ? "applied" : "already_done"
            },
            cancellationToken);
        return result;
    }

    private async Task<Result<BillingPaymentActionResult>> PaymentActionOnceAsync(
        Guid tenantId,
        string reference,
        BillingAdminActor actor,
        bool confirm,
        CancellationToken cancellationToken)
    {
        await using var scope = OpenTenant(tenantId, actor);
        var database = scope.Context.Database;
        await using var transaction = database.IsRelational()
            ? await database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken)
            : null;

        // The context is filtered to the tenant: another tenant's reference is "not found".
        var payment = await scope.Context.Payments.AsNoTracking()
            .SingleOrDefaultAsync(item => item.ProviderReference == reference, cancellationToken);
        if (payment is null)
        {
            return Result<BillingPaymentActionResult>.Failure(BillingErrors.PaymentNotFound);
        }

        var target = confirm ? PaymentStatus.Confirmed : PaymentStatus.Cancelled;
        var changed = payment.Status != target;
        if (changed)
        {
            if (payment.Status != PaymentStatus.Pending)
            {
                return Result<BillingPaymentActionResult>.Failure(
                    confirm ? BillingAdminErrors.PaymentCancelled : BillingAdminErrors.PaymentAlreadyConfirmed);
            }

            var outcome = confirm
                ? await scope.Service.ConfirmManualPaymentAsync(reference, cancellationToken)
                : await scope.Service.RejectPendingPaymentAsync(reference, cancellationToken);
            if (outcome.IsFailure)
            {
                return Result<BillingPaymentActionResult>.Failure(outcome.Error!);
            }
        }

        if (transaction is not null)
        {
            await transaction.CommitAsync(cancellationToken);
        }

        return Result<BillingPaymentActionResult>.Success(
            await ResultAsync(scope, reference, changed, cancellationToken));
    }

    private async Task<BillingPaymentActionResult> ResultAsync(
        TenantScope scope,
        string reference,
        bool changed,
        CancellationToken cancellationToken)
    {
        var payment = await ProjectPayments(scope.Context.Payments.AsNoTracking()
                .Where(item => item.ProviderReference == reference), scope.Context)
            .SingleAsync(cancellationToken);
        var subscription = await scope.Service.GetCurrentSubscriptionAsync(cancellationToken);
        return new BillingPaymentActionResult(WithExpiry([payment])[0], subscription, changed);
    }

    /// <summary>Payment rows; <paramref name="source"/> is the context the payments come from (default: the admin context).</summary>
    private IQueryable<BillingPaymentRow> ProjectPayments(IQueryable<BillingPayment> payments, BillingDbContext? source = null) =>
        from payment in payments
        join plan in (source ?? dbContext).Plans.AsNoTracking() on payment.PlanId equals plan.Id
        select new BillingPaymentRow(
            payment.Id,
            payment.TenantId,
            payment.SubscriptionId,
            payment.ProviderReference,
            payment.Purpose,
            payment.Status,
            false,
            plan.Code,
            payment.AmountMinorUnits,
            payment.Currency,
            payment.CreatedAt,
            payment.DueAt,
            payment.ConfirmedAt);

    private List<BillingPaymentRow> WithExpiry(IEnumerable<BillingPaymentRow> rows)
    {
        var now = timeProvider.GetUtcNow();
        return rows.Select(row => row with { IsExpired = row.Status == PaymentStatus.Pending && row.DueAt <= now }).ToList();
    }

    private TenantScope OpenTenant(Guid tenantId, BillingAdminActor actor)
    {
        if (tenantId == Guid.Empty)
        {
            throw new ArgumentException("A target tenant is required.", nameof(tenantId));
        }

        var context = tenantContexts.Create(tenantId);
        var service = new BillingService(
            context,
            new FixedBillingTenant(tenantId),
            paymentProvider,
            new AdminAuditLogger(auditLogger, tenantId, actor),
            timeProvider,
            cache);
        return new TenantScope(context, service);
    }

    private static Error? ValidateActor(BillingAdminActor actor)
    {
        ArgumentNullException.ThrowIfNull(actor);
        var reason = actor.Reason?.Trim() ?? string.Empty;
        return actor.UserId == Guid.Empty ||
               string.IsNullOrWhiteSpace(actor.Permission) ||
               reason.Length < BillingAdminActor.MinReasonLength ||
               reason.Length > BillingAdminActor.MaxReasonLength
            ? BillingAdminErrors.ReasonRequired
            : null;
    }

    private Task AuditAsync(
        string action,
        Guid tenantId,
        string? resourceId,
        BillingAdminActor actor,
        Error? error,
        IDictionary<string, string>? extra,
        CancellationToken cancellationToken)
    {
        var metadata = AdminAuditLogger.Metadata(tenantId, actor);
        metadata["outcome"] = extra is not null && extra.TryGetValue("outcome", out var outcome)
            ? outcome
            : error is null ? "applied" : "failed";
        if (error is not null)
        {
            metadata["errorCode"] = error.Code;
        }

        foreach (var (key, value) in extra ?? new Dictionary<string, string>())
        {
            metadata.TryAdd(key, value);
        }

        return auditLogger.LogAsync(new AuditEntry(action, "BillingAdmin", resourceId, metadata), cancellationToken);
    }

    private static (int Page, int Size) Paging(int page, int size) =>
        (Math.Max(1, page), Math.Clamp(size, 1, MaxPageSize));

    private sealed class TenantScope(BillingDbContext context, BillingService service) : IAsyncDisposable
    {
        public BillingDbContext Context { get; } = context;

        public BillingService Service { get; } = service;

        public ValueTask DisposeAsync() => Context.DisposeAsync();
    }
}

/// <summary>Tenant context fixed to the admin operation's explicit target tenant.</summary>
internal sealed class FixedBillingTenant(Guid tenantId) : ITenantContext, ICurrentTenant
{
    public Guid TenantId { get; } = tenantId;

    public bool IsResolved => true;

    Guid? ICurrentTenant.TenantId => TenantId;
}

/// <summary>
/// Adds the platform actor, permission, reason and target tenant to the audit entries that
/// the tenant Billing rules write during an admin action.
/// </summary>
internal sealed class AdminAuditLogger(IAuditLogger inner, Guid tenantId, BillingAdminActor actor) : IAuditLogger
{
    public Task LogAsync(AuditEntry entry, CancellationToken ct)
    {
        var metadata = Metadata(tenantId, actor);
        foreach (var (key, value) in entry.Metadata ?? new Dictionary<string, string>())
        {
            metadata[key] = value;
        }

        return inner.LogAsync(entry with { Metadata = metadata }, ct);
    }

    public static Dictionary<string, string> Metadata(Guid tenantId, BillingAdminActor actor)
    {
        var metadata = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["source"] = "platform-admin",
            ["targetTenantId"] = tenantId.ToString(),
            ["actorUserId"] = actor.UserId.ToString(),
            ["permission"] = actor.Permission,
            ["reason"] = actor.Reason.Trim()
        };
        if (!string.IsNullOrWhiteSpace(actor.CorrelationId))
        {
            metadata["correlationId"] = actor.CorrelationId;
        }

        return metadata;
    }
}

/// <summary>Production factory: a BillingDbContext on the same database, filtered to one tenant.</summary>
internal sealed class BillingTenantDbContextFactory(
    DbContextOptions<BillingDbContext> options,
    Buildy.BuildingBlocks.Application.Events.IDomainEventDispatcher dispatcher) : IBillingTenantDbContextFactory
{
    public BillingDbContext Create(Guid tenantId) => new(options, new FixedBillingTenant(tenantId), dispatcher);
}
