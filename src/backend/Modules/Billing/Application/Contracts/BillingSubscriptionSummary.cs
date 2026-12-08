using Buildy.Modules.Billing.Domain.Subscriptions;

namespace Buildy.Modules.Billing.Application.Contracts;

/// <summary>Describes a tenant's current subscription and any pending change.</summary>
public sealed record BillingSubscriptionSummary(
    Guid Id,
    string PlanCode,
    SubscriptionStatus Status,
    DateTimeOffset CurrentPeriodStart,
    DateTimeOffset CurrentPeriodEnd,
    bool CancelAtPeriodEnd,
    string? PendingPlanCode,
    string? PendingPaymentReference,
    string? PaymentInstructions);
