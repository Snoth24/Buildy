using Buildy.BuildingBlocks.Domain.MultiTenancy;
using Buildy.BuildingBlocks.SharedKernel.Domain;

namespace Buildy.Modules.Billing.Domain.Payments;

public sealed class BillingPayment : Entity<Guid>, ITenantOwned
{
    private BillingPayment()
    {
    }

    public BillingPayment(
        Guid id,
        Guid tenantId,
        Guid subscriptionId,
        Guid planId,
        string providerReference,
        PaymentPurpose purpose,
        long amountMinorUnits,
        string currency,
        string instructions,
        DateTimeOffset createdAt,
        DateTimeOffset dueAt)
        : base(id)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(providerReference);
        ArgumentException.ThrowIfNullOrWhiteSpace(currency);
        ArgumentException.ThrowIfNullOrWhiteSpace(instructions);
        if (tenantId == Guid.Empty || subscriptionId == Guid.Empty || planId == Guid.Empty)
        {
            throw new ArgumentException("Tenant, subscription and plan IDs are required.");
        }

        if (amountMinorUnits < 0 || dueAt <= createdAt)
        {
            throw new ArgumentOutOfRangeException(nameof(amountMinorUnits));
        }

        TenantId = tenantId;
        SubscriptionId = subscriptionId;
        PlanId = planId;
        ProviderReference = providerReference.Trim();
        Purpose = purpose;
        AmountMinorUnits = amountMinorUnits;
        Currency = currency.Trim().ToUpperInvariant();
        Instructions = instructions.Trim();
        Status = PaymentStatus.Pending;
        CreatedAt = createdAt;
        DueAt = dueAt;
    }

    public Guid TenantId { get; private set; }

    public Guid SubscriptionId { get; private set; }

    public Guid PlanId { get; private set; }

    public string ProviderReference { get; private set; } = string.Empty;

    public PaymentPurpose Purpose { get; private set; }

    public long AmountMinorUnits { get; private set; }

    public string Currency { get; private set; } = string.Empty;

    public string Instructions { get; private set; } = string.Empty;

    public PaymentStatus Status { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset DueAt { get; private set; }

    public DateTimeOffset? ConfirmedAt { get; private set; }

    public void Confirm(DateTimeOffset now)
    {
        if (Status != PaymentStatus.Pending || now >= DueAt)
        {
            throw new InvalidOperationException("Only a pending, non-expired payment can be confirmed.");
        }

        Status = PaymentStatus.Confirmed;
        ConfirmedAt = now;
    }

    public void Cancel()
    {
        if (Status == PaymentStatus.Pending)
        {
            Status = PaymentStatus.Cancelled;
        }
    }
}
