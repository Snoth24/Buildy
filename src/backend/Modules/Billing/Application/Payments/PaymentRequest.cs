namespace Buildy.Modules.Billing.Application.Payments;

public sealed record PaymentRequest(
    string ProviderReference,
    DateTimeOffset DueAt,
    string Instructions);
