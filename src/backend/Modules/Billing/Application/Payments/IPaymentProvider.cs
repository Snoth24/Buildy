namespace Buildy.Modules.Billing.Application.Payments;

public interface IPaymentProvider
{
    Task<PaymentRequest> CreatePaymentRequestAsync(
        Guid tenantId,
        Guid subscriptionId,
        long amountMinorUnits,
        string currency,
        CancellationToken cancellationToken);
}
