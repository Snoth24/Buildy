using Buildy.BuildingBlocks.Domain.MultiTenancy;
using Buildy.BuildingBlocks.SharedKernel.Domain;

namespace Buildy.Modules.Billing.Domain.Usage;

public sealed class BillingUsage : Entity<Guid>, ITenantOwned
{
    private BillingUsage()
    {
    }

    public BillingUsage(
        Guid id,
        Guid tenantId,
        string limitCode,
        string? scopeKey,
        DateTimeOffset periodStart)
        : base(id)
    {
        if (tenantId == Guid.Empty)
        {
            throw new ArgumentException("Tenant ID is required.", nameof(tenantId));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(limitCode);
        TenantId = tenantId;
        LimitCode = limitCode;
        ScopeKey = scopeKey ?? string.Empty;
        PeriodStart = periodStart;
        ConcurrencyStamp = Guid.NewGuid();
    }

    public Guid TenantId { get; private set; }

    public string LimitCode { get; private set; } = string.Empty;

    public string ScopeKey { get; private set; } = string.Empty;

    public DateTimeOffset PeriodStart { get; private set; }

    public int Amount { get; private set; }

    public Guid ConcurrencyStamp { get; private set; }

    public void Adjust(int amount)
    {
        if (amount == 0)
        {
            throw new ArgumentOutOfRangeException(nameof(amount));
        }

        var updatedAmount = checked(Amount + amount);
        if (updatedAmount < 0)
        {
            throw new InvalidOperationException("Usage cannot be reduced below zero.");
        }

        Amount = updatedAmount;
        ConcurrencyStamp = Guid.NewGuid();
    }
}
