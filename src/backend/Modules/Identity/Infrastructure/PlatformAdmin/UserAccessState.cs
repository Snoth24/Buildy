using Buildy.BuildingBlocks.Application.Caching;
using Buildy.Modules.Identity.Domain.Tenants;
using Buildy.Modules.Identity.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Buildy.Modules.Identity.Infrastructure.PlatformAdmin;

/// <summary>
/// What the JWT validation needs to know about the caller beyond the token (SA-04): whether the
/// account is locked by the platform or the token's membership is inactive, and from when its
/// sessions were revoked. Cached globally for <see cref="Expiration"/> per (user, tenant) and removed,
/// on every node, whenever an operator changes the account or one of its memberships.
/// </summary>
public sealed class UserAccessState(IdentityDbContext dbContext, ICacheService cache) : IUserAccessStateReader
{
    public static readonly TimeSpan Expiration = TimeSpan.FromSeconds(30);

    public static string Key(Guid userId, Guid? tenantId) =>
        $"identity:access:{userId:N}:{(tenantId is Guid tenant ? tenant.ToString("N") : "none")}";

    public static string UserTag(Guid userId) => $"identity:access:user:{userId:N}";

    public Task<UserAccessSnapshot> GetAsync(Guid userId, Guid? tenantId, CancellationToken ct = default) =>
        cache.GetOrCreateAsync(
            Key(userId, tenantId),
            token => new ValueTask<UserAccessSnapshot>(LoadAsync(userId, tenantId, token)),
            new CacheOptions { Scope = CacheScope.Global, Expiration = Expiration },
            [UserTag(userId)],
            ct);

    public Task InvalidateAsync(Guid userId, CancellationToken ct = default) =>
        cache.RemoveByTagAsync(UserTag(userId), ct);

    private async Task<UserAccessSnapshot> LoadAsync(Guid userId, Guid? tenantId, CancellationToken ct)
    {
        var user = await dbContext.Users.AsNoTracking()
            .Where(item => item.Id == userId)
            .Select(item => new { item.LockedByPlatformAt, item.SessionsRevokedAt })
            .SingleOrDefaultAsync(ct);
        if (user is null)
        {
            return new UserAccessSnapshot(Blocked: true, null);
        }

        TenantRole? role = null;
        if (tenantId is Guid tenant)
        {
            var membership = await dbContext.TenantMemberships.IgnoreQueryFilters().AsNoTracking()
                .Where(item => item.UserId == userId && item.TenantId == tenant && item.IsActive)
                .Select(item => (TenantRole?)item.Role)
                .SingleOrDefaultAsync(ct);
            if (membership is null)
            {
                return new UserAccessSnapshot(Blocked: true, user.SessionsRevokedAt);
            }

            role = membership;
        }

        return new UserAccessSnapshot(user.LockedByPlatformAt is not null, user.SessionsRevokedAt, role?.ToString());
    }
}

/// <param name="Blocked">Platform lock, deleted account, or inactive membership of the token's tenant.</param>
/// <param name="SessionsRevokedAt">Tokens issued (nbf) before this second are rejected.</param>
/// <param name="Role">Current role of the membership in the token's tenant (SA-05); null without tenant.</param>
public sealed record UserAccessSnapshot(bool Blocked, DateTimeOffset? SessionsRevokedAt, string? Role = null)
{
    public bool Rejects(DateTimeOffset tokenIssuedAt) =>
        Blocked || (SessionsRevokedAt is DateTimeOffset revokedAt && tokenIssuedAt < revokedAt);

    /// <summary>
    /// True when the token's roles are not exactly the membership's current role: after a role change
    /// the old token stops working and a refresh issues one with the new role.
    /// </summary>
    public bool RejectsRoles(IReadOnlyCollection<string> tokenRoles) =>
        Role is not null &&
        !(tokenRoles.Count == 1 && string.Equals(tokenRoles.First(), Role, StringComparison.OrdinalIgnoreCase));
}

/// <summary>Read side of <see cref="UserAccessState"/>, used by the JWT validation.</summary>
public interface IUserAccessStateReader
{
    Task<UserAccessSnapshot> GetAsync(Guid userId, Guid? tenantId, CancellationToken ct = default);
}
