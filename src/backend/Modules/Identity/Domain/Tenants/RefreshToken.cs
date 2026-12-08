using Buildy.BuildingBlocks.SharedKernel.Domain;

namespace Buildy.Modules.Identity.Domain.Tenants;

public sealed class RefreshToken : Entity<Guid>, ITenantOwned
{
    private RefreshToken()
    {
    }

    public RefreshToken(
        Guid id,
        Guid tenantId,
        Guid userId,
        string tokenHash,
        string userSecurityStamp,
        DateTimeOffset createdAt,
        DateTimeOffset expiresAt)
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

        ArgumentException.ThrowIfNullOrWhiteSpace(tokenHash);
        ArgumentException.ThrowIfNullOrWhiteSpace(userSecurityStamp);
        if (expiresAt <= createdAt)
        {
            throw new ArgumentOutOfRangeException(nameof(expiresAt), "A refresh token must expire after it is created.");
        }

        TenantId = tenantId;
        UserId = userId;
        TokenHash = tokenHash;
        UserSecurityStamp = userSecurityStamp;
        CreatedAt = createdAt;
        ExpiresAt = expiresAt;
        ConcurrencyStamp = Guid.NewGuid().ToString("N");
    }

    public Guid TenantId { get; private set; }

    public Guid UserId { get; private set; }

    public string TokenHash { get; private set; } = string.Empty;

    public string UserSecurityStamp { get; private set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset ExpiresAt { get; private set; }

    public DateTimeOffset? RevokedAt { get; private set; }

    public string ConcurrencyStamp { get; private set; } = string.Empty;

    public bool IsActive(DateTimeOffset now) => RevokedAt is null && ExpiresAt > now;

    public void Revoke(DateTimeOffset now)
    {
        RevokedAt = now;
        ConcurrencyStamp = Guid.NewGuid().ToString("N");
    }
}
