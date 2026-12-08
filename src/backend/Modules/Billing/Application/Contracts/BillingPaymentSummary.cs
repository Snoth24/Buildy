using Buildy.Modules.Billing.Domain.Payments;

namespace Buildy.Modules.Billing.Application.Contracts;

/// <summary>Describes a payment awaiting manual settlement or its final status.</summary>
public sealed record BillingPaymentSummary(
    string ProviderReference,
    PaymentPurpose Purpose,
    PaymentStatus Status,
    long AmountMinorUnits,
    string Currency,
    DateTimeOffset DueAt,
    string? Instructions);
