namespace Buildy.Modules.Billing.Application.Contracts;

/// <summary>Contains the subscription and payment request resulting from a plan change.</summary>
public sealed record BillingChangeResult(
    BillingSubscriptionSummary Subscription,
    BillingPaymentSummary? Payment);
