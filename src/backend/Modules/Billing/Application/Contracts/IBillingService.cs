using Buildy.BuildingBlocks.SharedKernel.Domain;

namespace Buildy.Modules.Billing.Application.Contracts;

public interface IBillingService
{
    Task<IReadOnlyList<BillingPlanSummary>> GetPlansAsync(CancellationToken cancellationToken);

    Task<BillingSubscriptionSummary> GetCurrentSubscriptionAsync(CancellationToken cancellationToken);

    Task<Result<BillingChangeResult>> ChangePlanAsync(
        string planCode,
        CancellationToken cancellationToken);

    Task<Result<BillingPaymentSummary>> RequestRenewalAsync(CancellationToken cancellationToken);

    Task<Result<BillingSubscriptionSummary>> CancelAtPeriodEndAsync(CancellationToken cancellationToken);

    Task<Result<BillingSubscriptionSummary>> ConfirmManualPaymentAsync(
        string providerReference,
        CancellationToken cancellationToken);
}
