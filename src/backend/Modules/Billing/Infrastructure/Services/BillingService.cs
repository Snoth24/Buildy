using Buildy.BuildingBlocks.Application.Caching;
using Buildy.BuildingBlocks.Application.Contracts;
using Buildy.BuildingBlocks.Domain.MultiTenancy;
using Buildy.BuildingBlocks.Domain.Security;
using Buildy.BuildingBlocks.SharedKernel.Domain;
using Buildy.Modules.Billing.Application.Contracts;
using Buildy.Modules.Billing.Application.Payments;
using Buildy.Modules.Billing.Domain.Payments;
using Buildy.Modules.Billing.Domain.Plans;
using Buildy.Modules.Billing.Domain.Subscriptions;
using Buildy.Modules.Billing.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Buildy.Modules.Billing.Infrastructure.Services;

public sealed class BillingService(
    BillingDbContext dbContext,
    ITenantContext tenantContext,
    IPaymentProvider paymentProvider,
    IAuditLogger auditLogger,
    TimeProvider timeProvider,
    ICacheService? cache = null) : IBillingService
{
    public async Task<IReadOnlyList<BillingPlanSummary>> GetPlansAsync(CancellationToken cancellationToken)
    {
        // Global plan catalog (docs/caching.md); invalidated with the "billing:plans" tag.
        return cache is null
            ? await LoadPlansAsync(cancellationToken)
            : await cache.GetOrCreateAsync(
                PlanCatalogCache.AllPlansKey,
                token => new ValueTask<BillingPlanSummary[]>(LoadPlansAsync(token)),
                PlanCatalogCache.Options,
                PlanCatalogCache.Tags,
                cancellationToken);
    }

    private async Task<BillingPlanSummary[]> LoadPlansAsync(CancellationToken cancellationToken)
    {
        var plans = await dbContext.Plans
            .AsNoTracking()
            .OrderBy(plan => plan.MonthlyPriceMinorUnits)
            .ToArrayAsync(cancellationToken);

        return plans.Select(ToSummary).ToArray();
    }

    public async Task<BillingSubscriptionSummary> GetCurrentSubscriptionAsync(
        CancellationToken cancellationToken)
    {
        RequireTenant();
        var now = timeProvider.GetUtcNow();
        var subscription = await dbContext.Subscriptions
            .SingleOrDefaultAsync(cancellationToken);

        if (subscription is null)
        {
            var freePlan = await dbContext.Plans
                .AsNoTracking()
                .SingleAsync(plan => plan.Id == BuiltInPlans.FreeId, cancellationToken);
            return ToSummary(null, freePlan, now, null);
        }

        await ReconcilePendingPaymentAsync(subscription, now, cancellationToken);
        var oldStatus = subscription.Status;
        subscription.MarkPastDue(now);
        if (oldStatus != subscription.Status)
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            var planCode = await GetPlanCodeAsync(subscription.PlanId, cancellationToken);
            await LogPlanChangeAsync(
                subscription.Id,
                planCode,
                subscription.Status == SubscriptionStatus.Cancelled ? "free" : planCode,
                subscription.Status.ToString().ToLowerInvariant(),
                cancellationToken);
        }

        var plan = await dbContext.Plans
            .AsNoTracking()
            .SingleAsync(item => item.Id == subscription.PlanId, cancellationToken);
        var pendingPayment = await FindPendingPaymentAsync(subscription, cancellationToken);
        var pendingPlanCode = subscription.PendingPlanId is Guid pendingPlanId
            ? await GetPlanCodeAsync(pendingPlanId, cancellationToken)
            : null;

        return ToSummary(subscription, plan, now, pendingPayment, pendingPlanCode);
    }

    public async Task<Result<BillingChangeResult>> ChangePlanAsync(
        string planCode,
        CancellationToken cancellationToken)
    {
        var tenantId = RequireTenant();
        ArgumentException.ThrowIfNullOrWhiteSpace(planCode);

        var normalizedCode = planCode.Trim().ToLowerInvariant();
        var targetPlan = await dbContext.Plans
            .SingleOrDefaultAsync(plan => plan.Code == normalizedCode, cancellationToken);
        if (targetPlan is null)
        {
            return Result<BillingChangeResult>.Failure(BillingErrors.PlanNotFound);
        }

        var now = timeProvider.GetUtcNow();
        var subscription = await GetOrCreateSubscriptionAsync(tenantId, now, cancellationToken);
        var isNewSubscription = dbContext.Entry(subscription).State == EntityState.Added;
        await ReconcilePendingPaymentAsync(subscription, now, cancellationToken);

        if (targetPlan.Id == BuiltInPlans.FreeId && subscription.PendingPaymentReference is not null)
        {
            var oldPlanCode = await GetPlanCodeAsync(subscription.PlanId, cancellationToken);
            var paymentReference = subscription.PendingPaymentReference;
            var pendingPayment = await dbContext.Payments
                .SingleOrDefaultAsync(item => item.ProviderReference == paymentReference, cancellationToken);
            pendingPayment?.Cancel();
            subscription.CancelPendingPayment(paymentReference, now);
            if (subscription.PlanId != BuiltInPlans.FreeId)
            {
                subscription.ChangePlan(targetPlan.Id, now);
            }

            await dbContext.SaveChangesAsync(cancellationToken);
            await LogPlanChangeAsync(
                subscription.Id,
                oldPlanCode,
                targetPlan.Code,
                "pending_change_cancelled",
                cancellationToken);

            return Result<BillingChangeResult>.Success(new BillingChangeResult(
                await CreateSubscriptionSummaryAsync(subscription, now, cancellationToken),
                null));
        }

        if (subscription.PlanId == targetPlan.Id && subscription.PendingPaymentReference is null)
        {
            if (isNewSubscription)
            {
                await dbContext.SaveChangesAsync(cancellationToken);
                await LogPlanChangeAsync(
                    subscription.Id,
                    "none",
                    targetPlan.Code,
                    "active",
                    cancellationToken);
            }

            var summary = await CreateSubscriptionSummaryAsync(subscription, now, cancellationToken);
            return Result<BillingChangeResult>.Success(new BillingChangeResult(summary, null));
        }

        if (subscription.PendingPaymentReference is not null)
        {
            return Result<BillingChangeResult>.Failure(BillingErrors.PaymentAlreadyPending);
        }

        var currentPlanCode = await GetPlanCodeAsync(subscription.PlanId, cancellationToken);
        if (targetPlan.Id == BuiltInPlans.FreeId)
        {
            subscription.ChangePlan(targetPlan.Id, now);
            await dbContext.SaveChangesAsync(cancellationToken);
            await LogPlanChangeAsync(
                subscription.Id,
                currentPlanCode,
                targetPlan.Code,
                "active",
                cancellationToken);

            var summary = await CreateSubscriptionSummaryAsync(subscription, now, cancellationToken);
            return Result<BillingChangeResult>.Success(new BillingChangeResult(summary, null));
        }

        var paymentRequest = await paymentProvider.CreatePaymentRequestAsync(
            tenantId,
            subscription.Id,
            targetPlan.MonthlyPriceMinorUnits,
            targetPlan.Currency,
            cancellationToken);
        var payment = new BillingPayment(
            Guid.NewGuid(),
            tenantId,
            subscription.Id,
            targetPlan.Id,
            paymentRequest.ProviderReference,
            PaymentPurpose.PlanChange,
            targetPlan.MonthlyPriceMinorUnits,
            targetPlan.Currency,
            paymentRequest.Instructions,
            now,
            paymentRequest.DueAt);

        subscription.RequestPlanChange(targetPlan.Id, payment.ProviderReference, now);
        dbContext.Payments.Add(payment);
        await dbContext.SaveChangesAsync(cancellationToken);
        await LogPlanChangeAsync(
            subscription.Id,
            currentPlanCode,
            targetPlan.Code,
            "pending_payment",
            cancellationToken);

        var subscriptionSummary = await CreateSubscriptionSummaryAsync(subscription, now, cancellationToken);
        return Result<BillingChangeResult>.Success(new BillingChangeResult(
            subscriptionSummary,
            ToSummary(payment, paymentRequest.Instructions)));
    }

    public async Task<Result<BillingPaymentSummary>> RequestRenewalAsync(CancellationToken cancellationToken)
    {
        var tenantId = RequireTenant();
        var now = timeProvider.GetUtcNow();
        var subscription = await dbContext.Subscriptions
            .SingleOrDefaultAsync(cancellationToken);

        if (subscription is null ||
            subscription.PlanId == BuiltInPlans.FreeId ||
            subscription.Status == SubscriptionStatus.Cancelled)
        {
            return Result<BillingPaymentSummary>.Failure(BillingErrors.SubscriptionNotRenewable);
        }

        await ReconcilePendingPaymentAsync(subscription, now, cancellationToken);
        if (subscription.PendingPaymentReference is not null)
        {
            return Result<BillingPaymentSummary>.Failure(BillingErrors.PaymentAlreadyPending);
        }

        var plan = await dbContext.Plans
            .SingleAsync(item => item.Id == subscription.PlanId, cancellationToken);
        var paymentRequest = await paymentProvider.CreatePaymentRequestAsync(
            tenantId,
            subscription.Id,
            plan.MonthlyPriceMinorUnits,
            plan.Currency,
            cancellationToken);
        var payment = new BillingPayment(
            Guid.NewGuid(),
            tenantId,
            subscription.Id,
            plan.Id,
            paymentRequest.ProviderReference,
            PaymentPurpose.Renewal,
            plan.MonthlyPriceMinorUnits,
            plan.Currency,
            paymentRequest.Instructions,
            now,
            paymentRequest.DueAt);

        subscription.RequestRenewal(payment.ProviderReference, now);
        dbContext.Payments.Add(payment);
        await dbContext.SaveChangesAsync(cancellationToken);
        var planCode = await GetPlanCodeAsync(subscription.PlanId, cancellationToken);
        await LogPlanChangeAsync(
            subscription.Id,
            planCode,
            planCode,
            "renewal_pending",
            cancellationToken);

        return Result<BillingPaymentSummary>.Success(ToSummary(payment, paymentRequest.Instructions));
    }

    public async Task<Result<BillingSubscriptionSummary>> CancelAtPeriodEndAsync(
        CancellationToken cancellationToken)
    {
        RequireTenant();
        var now = timeProvider.GetUtcNow();
        var subscription = await dbContext.Subscriptions.SingleOrDefaultAsync(cancellationToken);
        if (subscription is null)
        {
            return Result<BillingSubscriptionSummary>.Failure(BillingErrors.SubscriptionNotRenewable);
        }

        await ReconcilePendingPaymentAsync(subscription, now, cancellationToken);
        if (subscription.PlanId == BuiltInPlans.FreeId)
        {
            if (subscription.PendingPaymentReference is null)
            {
                return Result<BillingSubscriptionSummary>.Failure(BillingErrors.SubscriptionNotRenewable);
            }

            var paymentReference = subscription.PendingPaymentReference;
            var pendingPayment = await dbContext.Payments
                .SingleOrDefaultAsync(item => item.ProviderReference == paymentReference, cancellationToken);
            pendingPayment?.Cancel();
            subscription.CancelPendingPayment(paymentReference, now);
            await dbContext.SaveChangesAsync(cancellationToken);
            await LogPlanChangeAsync(
                subscription.Id,
                "pending",
                "free",
                "pending_change_cancelled",
                cancellationToken);
            return Result<BillingSubscriptionSummary>.Success(
                await CreateSubscriptionSummaryAsync(subscription, now, cancellationToken));
        }

        if (subscription.PendingPaymentReference is not null)
        {
            var pendingPayment = await dbContext.Payments
                .SingleOrDefaultAsync(
                    item => item.ProviderReference == subscription.PendingPaymentReference,
                    cancellationToken);
            if (pendingPayment is not null)
            {
                pendingPayment.Cancel();
            }

            subscription.CancelPendingPayment(subscription.PendingPaymentReference, now);
        }

        var oldPlanCode = await GetPlanCodeAsync(subscription.PlanId, cancellationToken);
        subscription.ScheduleCancellation(now);
        await dbContext.SaveChangesAsync(cancellationToken);
        await LogPlanChangeAsync(
            subscription.Id,
            oldPlanCode,
            "cancellation_scheduled",
            "cancel_at_period_end",
            cancellationToken);

        return Result<BillingSubscriptionSummary>.Success(
            await CreateSubscriptionSummaryAsync(subscription, now, cancellationToken));
    }

    public async Task<Result<BillingSubscriptionSummary>> ConfirmManualPaymentAsync(
        string providerReference,
        CancellationToken cancellationToken)
    {
        RequireTenant();
        ArgumentException.ThrowIfNullOrWhiteSpace(providerReference);

        var now = timeProvider.GetUtcNow();
        var payment = await dbContext.Payments
            .SingleOrDefaultAsync(
                item => item.ProviderReference == providerReference,
                cancellationToken);
        if (payment is null)
        {
            return Result<BillingSubscriptionSummary>.Failure(BillingErrors.PaymentNotFound);
        }

        if (payment.Status != PaymentStatus.Pending || now >= payment.DueAt)
        {
            return Result<BillingSubscriptionSummary>.Failure(BillingErrors.PaymentNotPending);
        }

        var subscription = await dbContext.Subscriptions
            .SingleOrDefaultAsync(item => item.Id == payment.SubscriptionId, cancellationToken);
        if (subscription is null ||
            subscription.PendingPaymentReference != payment.ProviderReference)
        {
            return Result<BillingSubscriptionSummary>.Failure(BillingErrors.PaymentNotPending);
        }

        var oldPlanCode = await GetPlanCodeAsync(subscription.PlanId, cancellationToken);
        payment.Confirm(now);
        if (payment.Purpose == PaymentPurpose.PlanChange)
        {
            subscription.ConfirmPlanChange(payment.PlanId, payment.ProviderReference, now);
        }
        else
        {
            subscription.ConfirmRenewal(payment.ProviderReference, now);
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        var newPlanCode = await GetPlanCodeAsync(subscription.PlanId, cancellationToken);
        if (oldPlanCode != newPlanCode || payment.Purpose == PaymentPurpose.Renewal)
        {
            await LogPlanChangeAsync(
                subscription.Id,
                oldPlanCode,
                newPlanCode,
                payment.Purpose == PaymentPurpose.Renewal ? "renewed" : "active",
                cancellationToken);
        }

        return Result<BillingSubscriptionSummary>.Success(
            await CreateSubscriptionSummaryAsync(subscription, now, cancellationToken));
    }

    /// <summary>
    /// Cancels a pending manual payment of the current tenant and its pending plan change or
    /// renewal; the subscription keeps its current plan. Used by platform administration
    /// (rejecting a payment that was not received); not exposed to tenant users.
    /// </summary>
    public async Task<Result<BillingSubscriptionSummary>> RejectPendingPaymentAsync(
        string providerReference,
        CancellationToken cancellationToken)
    {
        RequireTenant();
        ArgumentException.ThrowIfNullOrWhiteSpace(providerReference);

        var now = timeProvider.GetUtcNow();
        var payment = await dbContext.Payments
            .SingleOrDefaultAsync(item => item.ProviderReference == providerReference, cancellationToken);
        if (payment is null)
        {
            return Result<BillingSubscriptionSummary>.Failure(BillingErrors.PaymentNotFound);
        }

        if (payment.Status != PaymentStatus.Pending)
        {
            return Result<BillingSubscriptionSummary>.Failure(BillingErrors.PaymentNotPending);
        }

        var subscription = await dbContext.Subscriptions
            .SingleAsync(item => item.Id == payment.SubscriptionId, cancellationToken);
        var currentPlanCode = await GetPlanCodeAsync(subscription.PlanId, cancellationToken);
        var requestedPlanCode = await GetPlanCodeAsync(payment.PlanId, cancellationToken);
        payment.Cancel();
        if (subscription.PendingPaymentReference == payment.ProviderReference)
        {
            subscription.CancelPendingPayment(payment.ProviderReference, now);
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await LogPlanChangeAsync(
            subscription.Id,
            currentPlanCode,
            requestedPlanCode,
            "payment_rejected",
            cancellationToken);

        return Result<BillingSubscriptionSummary>.Success(
            await CreateSubscriptionSummaryAsync(subscription, now, cancellationToken));
    }

    private Guid RequireTenant()
    {
        if (!tenantContext.IsResolved || tenantContext.TenantId == Guid.Empty)
        {
            throw new InvalidOperationException("Billing operations require an authenticated tenant.");
        }

        return tenantContext.TenantId;
    }

    private async Task<Subscription> GetOrCreateSubscriptionAsync(
        Guid tenantId,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var subscription = await dbContext.Subscriptions.SingleOrDefaultAsync(cancellationToken);
        if (subscription is not null)
        {
            return subscription;
        }

        subscription = new Subscription(Guid.NewGuid(), tenantId, now);
        dbContext.Subscriptions.Add(subscription);
        return subscription;
    }

    private async Task ReconcilePendingPaymentAsync(
        Subscription subscription,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (subscription.PendingPaymentReference is not string reference)
        {
            return;
        }

        var payment = await dbContext.Payments
            .SingleOrDefaultAsync(item => item.ProviderReference == reference, cancellationToken);
        if (payment is not null &&
            payment.Status == PaymentStatus.Pending &&
            payment.DueAt > now)
        {
            return;
        }

        var currentPlanCode = await GetPlanCodeAsync(subscription.PlanId, cancellationToken);
        var pendingPlanCode = subscription.PendingPlanId is Guid pendingPlanId
            ? await GetPlanCodeAsync(pendingPlanId, cancellationToken)
            : currentPlanCode;
        payment?.Cancel();
        subscription.CancelPendingPayment(reference, now);
        await dbContext.SaveChangesAsync(cancellationToken);
        await LogPlanChangeAsync(
            subscription.Id,
            currentPlanCode,
            pendingPlanCode,
            payment is not null && payment.DueAt <= now ? "payment_expired" : "payment_unavailable",
            cancellationToken);
    }

    private async Task<BillingPayment?> FindPendingPaymentAsync(
        Subscription subscription,
        CancellationToken cancellationToken)
    {
        if (subscription.PendingPaymentReference is not string reference)
        {
            return null;
        }

        return await dbContext.Payments
            .AsNoTracking()
            .SingleOrDefaultAsync(item => item.ProviderReference == reference, cancellationToken);
    }

    private async Task<BillingSubscriptionSummary> CreateSubscriptionSummaryAsync(
        Subscription subscription,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var plan = await dbContext.Plans
            .AsNoTracking()
            .SingleAsync(item => item.Id == subscription.PlanId, cancellationToken);
        var pendingPayment = await FindPendingPaymentAsync(subscription, cancellationToken);
        var pendingPlanCode = subscription.PendingPlanId is Guid pendingPlanId
            ? await GetPlanCodeAsync(pendingPlanId, cancellationToken)
            : null;
        return ToSummary(subscription, plan, now, pendingPayment, pendingPlanCode);
    }

    private static BillingSubscriptionSummary ToSummary(
        Subscription? subscription,
        BillingPlan plan,
        DateTimeOffset now,
        BillingPayment? pendingPayment,
        string? pendingPlanCode = null) =>
        subscription is null
            ? new BillingSubscriptionSummary(
                Guid.Empty,
                plan.Code,
                SubscriptionStatus.Active,
                now,
                now.AddMonths(1),
                false,
                null,
                null,
                null)
            : new BillingSubscriptionSummary(
                subscription.Id,
                plan.Code,
                subscription.Status,
                subscription.CurrentPeriodStart,
                subscription.CurrentPeriodEnd,
                subscription.CancelAtPeriodEnd,
                pendingPlanCode,
                pendingPayment?.ProviderReference,
                pendingPayment?.Instructions);

    private static BillingPlanSummary ToSummary(BillingPlan plan) =>
        new(
            plan.Id,
            plan.Code,
            plan.Name,
            plan.MonthlyPriceMinorUnits,
            plan.Currency,
            Limits(plan));

    /// <summary>Configured limits of a plan; a limit without a value (not limited) is left out.</summary>
    internal static Dictionary<PlanLimit, int> Limits(BillingPlan plan)
    {
        var limits = new Dictionary<PlanLimit, int>
        {
            [PlanLimit.Websites] = plan.Websites,
            [PlanLimit.PagesPerWebsite] = plan.PagesPerWebsite,
            [PlanLimit.StorageMb] = plan.StorageMb,
            [PlanLimit.CustomDomains] = plan.CustomDomains,
            [PlanLimit.AiGenerationsPerMonth] = plan.AiGenerationsPerMonth,
            [PlanLimit.LeadsPerMonth] = plan.LeadsPerMonth
        };
        if (plan.ObjectsPerWebsite is int objects)
        {
            limits[PlanLimit.ObjectsPerWebsite] = objects;
        }

        return limits;
    }

    private static BillingPaymentSummary ToSummary(BillingPayment payment, string? instructions) =>
        new(
            payment.ProviderReference,
            payment.Purpose,
            payment.Status,
            payment.AmountMinorUnits,
            payment.Currency,
            payment.DueAt,
            instructions);

    private async Task<string> GetPlanCodeAsync(Guid planId, CancellationToken cancellationToken) =>
        await dbContext.Plans
            .AsNoTracking()
            .Where(plan => plan.Id == planId)
            .Select(plan => plan.Code)
            .SingleAsync(cancellationToken);

    private Task LogPlanChangeAsync(
        Guid subscriptionId,
        string previousPlan,
        string newPlan,
        string? status,
        CancellationToken cancellationToken) =>
        auditLogger.LogAsync(
            new AuditEntry(
                AuditActions.PlanChanged,
                "Subscription",
                subscriptionId.ToString(),
                new Dictionary<string, string>
                {
                    ["previousPlan"] = previousPlan,
                    ["newPlan"] = newPlan,
                    ["status"] = status ?? "active"
                }),
            cancellationToken);
}
