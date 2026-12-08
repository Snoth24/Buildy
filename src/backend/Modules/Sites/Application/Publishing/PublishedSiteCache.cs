using Buildy.BuildingBlocks.Application.Caching;

namespace Buildy.Modules.Sites.Application.Publishing;

/// <summary>
/// Cache entries of the public site (Tarea 11 / 14, docs/caching.md). Public requests are
/// anonymous, so both entries are global and keyed by ids that are unique across tenants:
///  - host → website id, under <see cref="HostsTag"/> (unknown hosts are cached too);
///  - website id → published snapshot, under <see cref="WebsiteTag"/>.
/// Invalidate after saving: publish/unpublish/delete remove the website tag; slug, domain and
/// delete changes remove the hosts tag.
/// </summary>
public static class PublishedSiteCache
{
    public const string HostsTag = "sites:hosts";

    public static string HostKey(string host) => $"sites:host:{host}";

    public static string SnapshotKey(Guid websiteId) => $"sites:published:{websiteId:N}";

    public static string WebsiteTag(Guid websiteId) => $"sites:website:{websiteId:N}";

    public static CacheOptions Options(int seconds) => new()
    {
        Scope = CacheScope.Global,
        Expiration = TimeSpan.FromSeconds(Math.Clamp(seconds, 5, 3600))
    };

    public static async Task InvalidateWebsiteAsync(ICacheService? cache, Guid websiteId, bool hosts, CancellationToken ct)
    {
        if (cache is null)
        {
            return;
        }

        await cache.RemoveByTagAsync(WebsiteTag(websiteId), ct);
        if (hosts)
        {
            await cache.RemoveByTagAsync(HostsTag, ct);
        }
    }
}

/// <summary>Cached value of a host lookup (a record, so "unknown host" can be cached too).</summary>
public sealed record CachedHost(Guid? WebsiteId);

/// <summary>
/// Cached value of a snapshot lookup; null JSON means "not published". <paramref name="TenantId"/> is
/// the site owner: public media is only served on a site's host when it belongs to that tenant
/// (fix B2-1). Entries cached before it existed carry null and are resolved from the database.
/// </summary>
public sealed record CachedSnapshot(string? Json, string? CanonicalHost = null, Guid? TenantId = null);
