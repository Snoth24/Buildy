using Buildy.BuildingBlocks.Application.Caching;
using Buildy.BuildingBlocks.Application.Contracts;
using Buildy.Modules.Identity.Domain.Tenants;
using Buildy.Modules.Identity.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Buildy.Modules.Identity.Infrastructure.PlatformAdmin;

/// <summary>Invalidates the cached status of one tenant after it changes.</summary>
public interface ITenantStatusCache
{
    Task InvalidateAsync(Guid tenantId, CancellationToken ct = default);
}

/// <summary>
/// Tenant status for Sites (public site, media, leads) and for access-token validation. Cached
/// globally for <see cref="Expiration"/> under one key per tenant, which a status change removes
/// (on every node, through the cache invalidation bus).
/// </summary>
public sealed class TenantStatusReader(IdentityDbContext dbContext, ICacheService cache)
    : ITenantStatusReader, ITenantStatusCache
{
    public static readonly TimeSpan Expiration = TimeSpan.FromSeconds(30);

    public static string Key(Guid tenantId) => $"identity:tenant-status:{tenantId:N}";

    public async Task<bool> IsSuspendedAsync(Guid tenantId, CancellationToken ct = default)
    {
        if (tenantId == Guid.Empty)
        {
            return false;
        }

        var cached = await cache.GetOrCreateAsync(
            Key(tenantId),
            async token => new CachedTenantStatus(
                await dbContext.Tenants.AsNoTracking()
                    .AnyAsync(tenant => tenant.Id == tenantId && tenant.Status == TenantStatus.Suspended, token)),
            new CacheOptions { Scope = CacheScope.Global, Expiration = Expiration },
            ct: ct);
        return cached.Suspended;
    }

    public Task InvalidateAsync(Guid tenantId, CancellationToken ct = default) =>
        cache.RemoveAsync(Key(tenantId), ct);
}

/// <summary>A record, so the "not suspended" answer is cached too.</summary>
public sealed record CachedTenantStatus(bool Suspended);
