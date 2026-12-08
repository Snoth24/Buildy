using Buildy.BuildingBlocks.SharedKernel.Domain;

namespace Buildy.Modules.Identity.Domain.Tenants;

public sealed class Tenant : Entity<Guid>
{
    public const int MaxStatusReasonLength = 500;
    public const int MinStatusReasonLength = 5;

    private Tenant()
    {
    }

    public Tenant(Guid id, string name, DateTimeOffset createdAt)
        : base(id)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (name.Length > 200)
        {
            throw new ArgumentOutOfRangeException(nameof(name), "Tenant names cannot exceed 200 characters.");
        }

        Name = name.Trim();
        CreatedAt = createdAt;
        Status = TenantStatus.Active;
    }

    public string Name { get; private set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; private set; }

    public TenantStatus Status { get; private set; } = TenantStatus.Active;

    /// <summary>When the status last changed; null while it never has.</summary>
    public DateTimeOffset? StatusChangedAt { get; private set; }

    /// <summary>Platform operator who last changed the status.</summary>
    public Guid? StatusChangedByUserId { get; private set; }

    /// <summary>Reason given for the last status change (suspension or reactivation).</summary>
    public string? StatusReason { get; private set; }

    public bool IsSuspended => Status == TenantStatus.Suspended;

    /// <summary>Suspends the tenant. Returns false when it already was suspended (nothing changes).</summary>
    public bool Suspend(string reason, Guid operatorUserId, DateTimeOffset now) =>
        ChangeStatus(TenantStatus.Suspended, reason, operatorUserId, now);

    /// <summary>Reactivates the tenant. Returns false when it already was active (nothing changes).</summary>
    public bool Reactivate(string reason, Guid operatorUserId, DateTimeOffset now) =>
        ChangeStatus(TenantStatus.Active, reason, operatorUserId, now);

    /// <summary>Trimmed reason, or null when it is missing or out of bounds.</summary>
    public static string? NormalizeStatusReason(string? reason)
    {
        var trimmed = reason?.Trim();
        return trimmed is { Length: >= MinStatusReasonLength and <= MaxStatusReasonLength } ? trimmed : null;
    }

    private bool ChangeStatus(TenantStatus status, string reason, Guid operatorUserId, DateTimeOffset now)
    {
        var normalized = NormalizeStatusReason(reason)
            ?? throw new ArgumentException(
                $"A reason of {MinStatusReasonLength} to {MaxStatusReasonLength} characters is required.",
                nameof(reason));
        if (operatorUserId == Guid.Empty)
        {
            throw new ArgumentException("The operator is required.", nameof(operatorUserId));
        }

        if (Status == status)
        {
            return false;
        }

        Status = status;
        StatusChangedAt = now;
        StatusChangedByUserId = operatorUserId;
        StatusReason = normalized;
        return true;
    }
}
