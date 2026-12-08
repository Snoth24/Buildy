using Buildy.BuildingBlocks.SharedKernel.Domain;

namespace Buildy.Modules.Billing.Application.Contracts;

public static class BillingErrors
{
    public static readonly Error PlanNotFound = new(
        "billing.plan_not_found",
        "The requested billing plan does not exist.");

    public static readonly Error PaymentAlreadyPending = new(
        "billing.payment_already_pending",
        "A subscription payment is already pending.");

    public static readonly Error PaymentNotFound = new(
        "billing.payment_not_found",
        "The requested payment does not exist.");

    public static readonly Error PaymentNotPending = new(
        "billing.payment_not_pending",
        "The payment is no longer pending or has expired.");

    public static readonly Error SubscriptionNotRenewable = new(
        "billing.subscription_not_renewable",
        "The current subscription cannot be renewed.");
}
