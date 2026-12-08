using Buildy.BuildingBlocks.SharedKernel.Domain;

namespace Buildy.Modules.Identity.Domain.Tenants;

public sealed class TenantMembership : Entity<Guid>, ITenantOwned
{
    private TenantMembership()
    {
    }

    public TenantMembership(
        Guid id,
        Guid tenantId,
        Guid userId,
        TenantRole role,
        DateTimeOffset createdAt)
        : base(id)
    {
        if (tenantId == Guid.Empty)
        {
            throw new ArgumentException("A tenant ID is required.", nameof(tenantId));
        }

        if (userId == Guid.Empty)
        {
            throw new ArgumentException("A user ID is required.", nameof(userId));
        }

        TenantId = tenantId;
        UserId = userId;
        Role = role;
        CreatedAt = createdAt;
        IsActive = true;
    }

    public Guid TenantId { get; private set; }

    public Guid UserId { get; private set; }

    public TenantRole Role { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public bool IsActive { get; private set; }

    public void ChangeRole(TenantRole role) => Role = role;

    public void Deactivate() => IsActive = false;

    public void Activate() => IsActive = true;
}
