using Buildy.BuildingBlocks.Application.Contracts;
using Buildy.BuildingBlocks.SharedKernel.Domain;
using Buildy.Modules.Billing.Domain.Payments;
using Buildy.Modules.Billing.Domain.Subscriptions;

namespace Buildy.Modules.Billing.Application.Contracts.Admin;

/// <summary>
/// Who performs a platform billing operation and why. Every admin action carries one; it is
/// written to the audit trail (docs/platform-admin/billing.md). The reason is required.
/// </summary>
public sealed record BillingAdminActor(Guid UserId, string Permission, string Reason, string? CorrelationId)
{
    public const int MaxReasonLength = 500;
    public const int MinReasonLength = 5;
}

/// <summary>A page of results; <see cref="Total"/> counts all matches.</summary>
public sealed record BillingAdminPage<T>(IReadOnlyList<T> Items, int Page, int PageSize, int Total);

/// <summary>Filters for the subscription list. All are optional and combined with AND.</summary>
public sealed record BillingSubscriptionQuery(
    Guid? TenantId = null,
    string? PlanCode = null,
    SubscriptionStatus? Status = null,
    bool? HasPendingPayment = null,
    int Page = 1,
    int PageSize = 25);

public sealed record BillingSubscriptionRow(
    Guid SubscriptionId,
    Guid TenantId,
    string PlanCode,
    string PlanName,
    SubscriptionStatus Status,
    DateTimeOffset CurrentPeriodStart,
    DateTimeOffset CurrentPeriodEnd,
    bool CancelAtPeriodEnd,
    string? PendingPlanCode,
    string? PendingPaymentReference,
    DateTimeOffset UpdatedAt);

/// <summary>Filters for the manual payment requests list.</summary>
public sealed record BillingPaymentQuery(
    PaymentStatus? Status = null,
    Guid? TenantId = null,
    string? Reference = null,
    int Page = 1,
    int PageSize = 25);

/// <summary>
/// A manual payment request. <see cref="Status"/> is the stored state (Pending, Confirmed,
/// Cancelled — a rejected or replaced request is Cancelled). <see cref="IsExpired"/> marks a
/// Pending request past its due date: it can no longer be confirmed and is cancelled the next
/// time the subscription is read.
/// </summary>
public sealed record BillingPaymentRow(
    Guid PaymentId,
    Guid TenantId,
    Guid SubscriptionId,
    string ProviderReference,
    PaymentPurpose Purpose,
    PaymentStatus Status,
    bool IsExpired,
    string PlanCode,
    long AmountMinorUnits,
    string Currency,
    DateTimeOffset CreatedAt,
    DateTimeOffset DueAt,
    DateTimeOffset? ConfirmedAt);

/// <summary>
/// Billing of one tenant. <see cref="Subscription"/> is null when the tenant never used
/// Billing: it is on the Free plan implicitly. Limits are those of the current plan; the
/// pending plan's limits apply only after its payment is confirmed.
/// </summary>
public sealed record BillingTenantDetail(
    Guid TenantId,
    BillingSubscriptionRow? Subscription,
    string EffectivePlanCode,
    IReadOnlyDictionary<PlanLimit, int> Limits,
    IReadOnlyList<BillingPaymentRow> RecentPayments);

/// <summary>Result of confirming or rejecting a payment. <see cref="Changed"/> is false on a repeated call.</summary>
public sealed record BillingPaymentActionResult(BillingPaymentRow Payment, BillingSubscriptionSummary Subscription, bool Changed);

public static class BillingAdminErrors
{
    public static readonly Error ReasonRequired = new(
        "billing.admin.reason_required",
        $"A reason of {BillingAdminActor.MinReasonLength}-{BillingAdminActor.MaxReasonLength} characters is required.");

    public static readonly Error SubscriptionNotFound = new(
        "billing.admin.subscription_not_found",
        "The tenant has no subscription. It is on the Free plan until it uses Billing.");

    public static readonly Error PaymentAlreadyConfirmed = new(
        "billing.admin.payment_already_confirmed",
        "The payment is already confirmed and cannot be rejected.");

    public static readonly Error PaymentCancelled = new(
        "billing.admin.payment_cancelled",
        "The payment was cancelled and cannot be confirmed.");
}
