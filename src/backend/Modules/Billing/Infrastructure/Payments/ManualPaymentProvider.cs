using Buildy.Modules.Billing.Application.Payments;

namespace Buildy.Modules.Billing.Infrastructure.Payments;

public sealed class ManualPaymentProvider(TimeProvider timeProvider) : IPaymentProvider
{
    public Task<PaymentRequest> CreatePaymentRequestAsync(
        Guid tenantId,
        Guid subscriptionId,
        long amountMinorUnits,
        string currency,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (tenantId == Guid.Empty || subscriptionId == Guid.Empty || amountMinorUnits <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(amountMinorUnits));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(currency);

        var reference = $"manual-{Guid.NewGuid():N}";
        var dueAt = timeProvider.GetUtcNow().AddDays(7);
        var instructions = $"Realiza una transferencia por {amountMinorUnits / 100m:F2} {currency.ToUpperInvariant()} e indica el código {reference}. El pago queda pendiente de verificación manual.";

        return Task.FromResult(new PaymentRequest(reference, dueAt, instructions));
    }
}
