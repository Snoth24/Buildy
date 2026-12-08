using Buildy.BuildingBlocks.Application.Caching;
using Buildy.Modules.Sites.Application.Abstractions;
using Buildy.Modules.Sites.Application.Options;
using Buildy.Modules.Sites.Application.Publishing;
using Buildy.Modules.Sites.Domain.ValueObjects;

namespace Buildy.Modules.Sites.Application.UseCases.PublicSite;

/// <summary>
/// Public host and snapshot lookups, shared by the public page and the public media routes. Both
/// are cached globally (see <see cref="PublishedSiteCache"/>) and ignore tenant filters: they only
/// return a website id and frozen published content.
/// </summary>
internal sealed class PublicSiteLookup(ISitesRepository repository, SitesOptions options, ICacheService? cache)
{
    /// <summary>Lower-case DNS characters only: anything else is rejected before any lookup.</summary>
    public static bool IsDnsHost(string host) =>
        host.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c is '.' or '-');

    /// <summary>The website served on <paramref name="host"/> (free subdomain or verified custom domain), if any.</summary>
    public async Task<Guid?> ResolveHostAsync(string host, CancellationToken ct)
    {
        async ValueTask<CachedHost> Lookup(CancellationToken token)
        {
            var slug = HostNames.SubdomainSlug(host, options.BaseDomain);
            var isPlatformHost = slug is not null ||
                                 string.Equals(host, options.BaseDomain.Trim().Trim('.'), StringComparison.OrdinalIgnoreCase);
            return new CachedHost(await repository.FindWebsiteIdForHostAsync(slug, isPlatformHost ? null : host, token));
        }

        var cached = cache is null
            ? await Lookup(ct)
            : await cache.GetOrCreateAsync(
                PublishedSiteCache.HostKey(host),
                Lookup,
                PublishedSiteCache.Options(options.PublicCacheSeconds),
                [PublishedSiteCache.HostsTag],
                ct);
        return cached.WebsiteId;
    }

    /// <summary>The published snapshot of a website, its canonical host and its owner tenant.</summary>
    public async Task<CachedSnapshot> LoadSnapshotAsync(Guid websiteId, CancellationToken ct)
    {
        var snapshot = cache is null
            ? await LookupSnapshotAsync(websiteId, ct)
            : await cache.GetOrCreateAsync(
                PublishedSiteCache.SnapshotKey(websiteId),
                token => new ValueTask<CachedSnapshot>(LookupSnapshotAsync(websiteId, token)),
                PublishedSiteCache.Options(options.PublicCacheSeconds),
                [PublishedSiteCache.WebsiteTag(websiteId)],
                ct);

        // An entry cached before TenantId existed: read the owner once more instead of guessing.
        return snapshot is { Json: not null, TenantId: null }
            ? await LookupSnapshotAsync(websiteId, ct)
            : snapshot;
    }

    private async Task<CachedSnapshot> LookupSnapshotAsync(Guid websiteId, CancellationToken ct)
    {
        var record = await repository.GetPublishedSnapshotAsync(websiteId, ct);
        return record is null
            ? new CachedSnapshot(null)
            : new CachedSnapshot(
                record.SnapshotJson,
                record.VerifiedCustomDomain ?? $"{record.Slug}.{options.BaseDomain.Trim().Trim('.')}",
                record.TenantId);
    }
}
