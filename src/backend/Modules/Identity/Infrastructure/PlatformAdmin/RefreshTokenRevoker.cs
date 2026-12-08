using Buildy.BuildingBlocks.Domain.MultiTenancy;
using Buildy.Modules.Identity.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Buildy.Modules.Identity.Infrastructure.PlatformAdmin;

/// <summary>
/// Revokes refresh tokens from a platform operation, which has no tenant of its own. Refresh tokens
/// are tenant-owned, so each tenant's tokens are written through a context bound to that tenant:
/// the tenant write validation stays on and the request never gets a tenant.
/// </summary>
public sealed class RefreshTokenRevoker(IdentityDbContext dbContext, DbContextOptions<IdentityDbContext> options)
{
    /// <summary>Revokes the user's active tokens in every tenant. Returns how many were revoked.</summary>
    public async Task<int> RevokeAllAsync(Guid userId, DateTimeOffset now, CancellationToken ct)
    {
        // Platform read across tenants: only the tenant ids, to scope each write.
        var tenantIds = await dbContext.RefreshTokens.IgnoreQueryFilters().AsNoTracking()
            .Where(token => token.UserId == userId && token.RevokedAt == null && token.ExpiresAt > now)
            .Select(token => token.TenantId)
            .Distinct()
            .ToListAsync(ct);

        var revoked = 0;
        foreach (var tenantId in tenantIds)
        {
            await using var tenantContext = ForTenant(tenantId);
            revoked += await RevokeAsync(tenantContext, userId, tenantId, now, ct);
            await tenantContext.SaveChangesAsync(ct);
        }

        return revoked;
    }

    /// <summary>A context bound to <paramref name="tenantId"/>, for platform writes on that tenant.</summary>
    public IdentityDbContext ForTenant(Guid tenantId) => new(options, new FixedTenant(tenantId));

    /// <summary>Marks the user's active tokens of one tenant as revoked; the caller saves.</summary>
    public static async Task<int> RevokeAsync(
        IdentityDbContext tenantContext,
        Guid userId,
        Guid tenantId,
        DateTimeOffset now,
        CancellationToken ct)
    {
        var tokens = await tenantContext.RefreshTokens
            .Where(token => token.UserId == userId && token.TenantId == tenantId &&
                            token.RevokedAt == null && token.ExpiresAt > now)
            .ToListAsync(ct);
        foreach (var token in tokens)
        {
            token.Revoke(now);
        }

        return tokens.Count;
    }

    private sealed class FixedTenant(Guid tenantId) : ICurrentTenant
    {
        public Guid? TenantId { get; } = tenantId;
    }
}
