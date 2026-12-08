using Buildy.BuildingBlocks.Application.Caching;
using Buildy.BuildingBlocks.Application.Contracts;
using Buildy.BuildingBlocks.Application.CQRS;
using Buildy.Modules.Sites.Application.Abstractions;
using Buildy.Modules.Sites.Application.Options;
using Buildy.Modules.Sites.Application.Publishing;
using Buildy.Modules.Sites.Domain.ValueObjects;

namespace Buildy.Modules.Sites.Application.UseCases.PublicSite;

/// <summary>A public request: the Host header and the request path.</summary>
public sealed record GetPublicPageQuery(string? Host, string? Path) : IQuery<PublicPageResult>;

/// <param name="StatusCode">200 for a page or file, 404 for unknown hosts, unpublished sites and missing pages.</param>
/// <param name="Html">The body: HTML page, sitemap.xml or robots.txt.</param>
/// <param name="WebsiteId">Set when the host belongs to a published site.</param>
/// <param name="ContentType">Media type of the body.</param>
public sealed record PublicPageResult(int StatusCode, string Html, Guid? WebsiteId, string ContentType = PublicPageResult.HtmlContentType)
{
    public const string HtmlContentType = "text/html; charset=utf-8";
    public const string XmlContentType = "application/xml; charset=utf-8";
    public const string TextContentType = "text/plain; charset=utf-8";
}

/// <summary>
/// Serves published sites by host (Tarea 11): "{slug}.{BaseDomain}" or a verified custom domain.
/// Anonymous: the lookup ignores tenant filters but only ever returns the frozen published
/// snapshot, never draft content. Both lookups are cached (see <see cref="PublishedSiteCache"/>).
/// Tarea 12: also serves /sitemap.xml and /robots.txt, and canonical URLs use the site's primary
/// host (verified custom domain, otherwise the free subdomain).
/// </summary>
public sealed class GetPublicPageHandler(
    ISitesRepository repository,
    SitesOptions options,
    ICacheService? cache = null,
    ITenantStatusReader? tenantStatus = null) : IQueryHandler<GetPublicPageQuery, PublicPageResult>
{
    private readonly PublicSiteLookup _lookup = new(repository, options, cache);

    public async Task<PublicPageResult> Handle(GetPublicPageQuery query, CancellationToken cancellationToken)
    {
        // Tarea 15B: reject malformed hosts and oversized paths before any lookup, so junk requests
        // neither reach the database nor fill the global host cache.
        var host = HostNames.NormalizeHost(query.Host);
        if (host is null || !IsDnsHost(host) || (query.Path?.Length ?? 0) > MaxPathLength)
        {
            return NotFound(null, null);
        }

        var websiteId = await ResolveHostAsync(host, cancellationToken);
        if (websiteId is null)
        {
            return NotFound(null, null);
        }

        var published = await LoadSnapshotAsync(websiteId.Value, cancellationToken);
        var snapshot = PublishedSiteSnapshot.FromJson(published.Json);
        if (snapshot is null)
        {
            return NotFound(null, null);
        }

        // SA-03: a suspended tenant's sites answer like an unpublished site (404, never cached).
        if (tenantStatus is not null && published.TenantId is Guid ownerTenantId &&
            await tenantStatus.IsSuspendedAsync(ownerTenantId, cancellationToken))
        {
            return NotFound(null, null);
        }

        var canonicalHost = published.CanonicalHost ?? host;
        var path = (query.Path ?? "/").Trim();
        if (string.Equals(path, "/sitemap.xml", StringComparison.OrdinalIgnoreCase))
        {
            return new PublicPageResult(200, PublishedSiteRenderer.RenderSitemap(snapshot, canonicalHost), snapshot.WebsiteId, PublicPageResult.XmlContentType);
        }

        if (string.Equals(path, "/robots.txt", StringComparison.OrdinalIgnoreCase))
        {
            return new PublicPageResult(200, PublishedSiteRenderer.RenderRobots(snapshot, canonicalHost), snapshot.WebsiteId, PublicPageResult.TextContentType);
        }

        var page = snapshot.FindPage(path);
        return page is null
            ? NotFound(snapshot.Name, snapshot.WebsiteId)
            : new PublicPageResult(200, PublishedSiteRenderer.RenderPage(snapshot, page, canonicalHost), snapshot.WebsiteId);
    }
    private Task<Guid?> ResolveHostAsync(string host, CancellationToken ct) => _lookup.ResolveHostAsync(host, ct);

    private Task<CachedSnapshot> LoadSnapshotAsync(Guid websiteId, CancellationToken ct) => _lookup.LoadSnapshotAsync(websiteId, ct);

    private const int MaxPathLength = 1024;

    private static bool IsDnsHost(string host) => PublicSiteLookup.IsDnsHost(host);

    private static PublicPageResult NotFound(string? siteName, Guid? websiteId) =>
        new(404, PublishedSiteRenderer.RenderNotFound(siteName), websiteId);
}
