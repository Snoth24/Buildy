using Buildy.BuildingBlocks.Domain.MultiTenancy;
using Buildy.BuildingBlocks.SharedKernel.Domain;
using Buildy.Modules.Billing.Domain.Plans;

namespace Buildy.Modules.Billing.Domain.Subscriptions;

public sealed class Subscription : AggregateRoot<Guid>, ITenantOwned
{
    private Subscription()
    {
    }

    public Subscription(Guid id, Guid tenantId, DateTimeOffset now)
        : base(id)
    {
        if (tenantId == Guid.Empty)
        {
            throw new ArgumentException("Tenant ID is required.", nameof(tenantId));
        }

        TenantId = tenantId;
        PlanId = BuiltInPlans.FreeId;
        Status = SubscriptionStatus.Active;
        CurrentPeriodStart = now;
        CurrentPeriodEnd = now.AddMonths(1);
        CreatedAt = now;
        UpdatedAt = now;
    }

    public Guid TenantId { get; private set; }

    public Guid PlanId { get; private set; }

    public Guid? PendingPlanId { get; private set; }

    public string? PendingPaymentReference { get; private set; }

    public SubscriptionStatus Status { get; private set; }

    public DateTimeOffset CurrentPeriodStart { get; private set; }

    public DateTimeOffset CurrentPeriodEnd { get; private set; }

    public bool CancelAtPeriodEnd { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public void RequestPlanChange(Guid planId, string paymentReference, DateTimeOffset now)
    {
        EnsureNoPendingPayment();
        ArgumentException.ThrowIfNullOrWhiteSpace(paymentReference);

        PendingPlanId = planId;
        PendingPaymentReference = paymentReference;
        UpdatedAt = now;
    }

    public void RequestRenewal(string paymentReference, DateTimeOffset now)
    {
        EnsureNoPendingPayment();
        ArgumentException.ThrowIfNullOrWhiteSpace(paymentReference);

        PendingPlanId = PlanId;
        PendingPaymentReference = paymentReference;
        UpdatedAt = now;
    }

    public void ChangePlan(Guid planId, DateTimeOffset now)
    {
        EnsureNoPendingPayment();

        PlanId = planId;
        Status = SubscriptionStatus.Active;
        CurrentPeriodStart = now;
        CurrentPeriodEnd = now.AddMonths(1);
        CancelAtPeriodEnd = false;
        UpdatedAt = now;
    }

    public void ConfirmPlanChange(Guid planId, string paymentReference, DateTimeOffset now)
    {
        EnsurePendingPayment(paymentReference, planId);

        PlanId = planId;
        Status = SubscriptionStatus.Active;
        CurrentPeriodStart = now;
        CurrentPeriodEnd = now.AddMonths(1);
        CancelAtPeriodEnd = false;
        ClearPendingPayment(now);
    }

    public void ConfirmRenewal(string paymentReference, DateTimeOffset now)
    {
        EnsurePendingPayment(paymentReference, PlanId);

        CurrentPeriodStart = CurrentPeriodEnd > now ? CurrentPeriodEnd : now;
        CurrentPeriodEnd = CurrentPeriodStart.AddMonths(1);
        Status = SubscriptionStatus.Active;
        CancelAtPeriodEnd = false;
        UpdatedAt = now;
        ClearPendingPayment(now);
    }

    public void CancelPendingPayment(string paymentReference, DateTimeOffset now)
    {
        if (!string.Equals(PendingPaymentReference, paymentReference, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("The payment does not match the pending subscription change.");
        }

        ClearPendingPayment(now);
    }

    public void ScheduleCancellation(DateTimeOffset now)
    {
        CancelAtPeriodEnd = true;
        UpdatedAt = now;
    }

    public void MarkPastDue(DateTimeOffset now)
    {
        if (Status == SubscriptionStatus.Active && CurrentPeriodEnd <= now)
        {
            Status = CancelAtPeriodEnd ? SubscriptionStatus.Cancelled : SubscriptionStatus.PastDue;
            UpdatedAt = now;
        }
    }

    private void EnsureNoPendingPayment()
    {
        if (PendingPaymentReference is not null)
        {
            throw new InvalidOperationException("A subscription payment is already pending.");
        }
    }

    private void EnsurePendingPayment(string paymentReference, Guid planId)
    {
        if (!string.Equals(PendingPaymentReference, paymentReference, StringComparison.Ordinal) ||
            PendingPlanId != planId)
        {
            throw new InvalidOperationException("The payment does not match the pending subscription change.");
        }
    }

    private void ClearPendingPayment(DateTimeOffset now)
    {
        PendingPlanId = null;
        PendingPaymentReference = null;
        UpdatedAt = now;
    }
}
