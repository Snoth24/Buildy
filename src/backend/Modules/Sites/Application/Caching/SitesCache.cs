using Buildy.BuildingBlocks.Application.Caching;
using Buildy.Modules.Sites.Domain.Entities;

namespace Buildy.Modules.Sites.Application.Caching;

/// <summary>
/// Cache entries of the Sites editor (Tarea 14B, docs/caching.md). Everything goes through
/// <see cref="ICacheService"/>.
/// <list type="bullet">
/// <item><description>Template catalog: <see cref="CacheScope.Global"/>, tag <see cref="TemplatesTag"/>.</description></item>
/// <item><description>
/// Website config and SEO (<c>GET /websites/{id}</c>, page list, SEO report) and page detail:
/// <see cref="CacheScope.Tenant"/>. The service prefixes keys and tags with the tenant id, so a
/// tenant never reads or invalidates another tenant's entries. Website entries carry
/// <see cref="EditorTag"/>; a page entry carries <see cref="PageTag"/>, because the page id is all a
/// lookup knows.
/// </description></item>
/// </list>
/// Rules: invalidate only after the database save succeeds; cache DTOs, never EF entities. The
/// public site entries (host and published snapshot) stay in
/// <see cref="Publishing.PublishedSiteCache"/>: they are anonymous, so they are global.
/// </summary>
public static class SitesCache
{
    public const string TemplatesTag = "sites:templates";

    public static readonly TimeSpan TemplatesExpiration = TimeSpan.FromHours(1);

    public static readonly TimeSpan EditorExpiration = TimeSpan.FromMinutes(5);

    public static string TemplatesKey(string? category) =>
        $"sites:templates:{(string.IsNullOrWhiteSpace(category) ? "all" : category.Trim().ToLowerInvariant())}";

    /// <summary>Null (all) or a short slug-like category; anything else bypasses the cache.</summary>
    public static bool IsCacheableCategory(string? category) =>
        string.IsNullOrWhiteSpace(category) ||
        (category.Trim().Length <= 40 && category.Trim().All(c => char.IsAsciiLetterOrDigit(c) || c == '-'));

    public static string WebsiteConfigKey(Guid websiteId) => $"sites:website:{websiteId:N}:config";

    public static string WebsitePagesKey(Guid websiteId) => $"sites:website:{websiteId:N}:pages";

    public static string SeoReportKey(Guid websiteId) => $"sites:website:{websiteId:N}:seo";

    public static string PageKey(Guid pageId) => $"sites:page:{pageId:N}";

    /// <summary>
    /// Tag of the editor entries of one website. It differs from the public snapshot tag, so saving
    /// a draft does not evict the published snapshot.
    /// </summary>
    public static string EditorTag(Guid websiteId) => $"sites:website:{websiteId:N}:editor";

    public static string PageTag(Guid pageId) => $"sites:page:{pageId:N}";

    public static CacheOptions GlobalOptions { get; } = new() { Scope = CacheScope.Global, Expiration = TemplatesExpiration };

    public static CacheOptions TenantOptions { get; } = new() { Scope = CacheScope.Tenant, Expiration = EditorExpiration };

    /// <summary>
    /// Reads through the tenant cache. Misses are cached as an empty <see cref="CachedValue{T}"/>,
    /// so an unknown id does not reach the database on every request.
    /// </summary>
    public static async Task<T?> GetOrLoadAsync<T>(
        ICacheService? cache,
        string key,
        IReadOnlyList<string> tags,
        Func<CancellationToken, Task<T?>> load,
        CancellationToken ct)
        where T : class
    {
        if (cache is null)
        {
            return await load(ct);
        }

        var cached = await cache.GetOrCreateAsync(
            key,
            async token => new CachedValue<T>(await load(token)),
            TenantOptions,
            tags,
            ct);
        return cached.Value;
    }

    /// <summary>A page changed (sections, title, slug, SEO): its entry and the website's editor entries.</summary>
    public static async Task InvalidatePageAsync(ICacheService? cache, Guid websiteId, Guid pageId, CancellationToken ct)
    {
        if (cache is null)
        {
            return;
        }

        await cache.RemoveByTagAsync(PageTag(pageId), ct);
        await cache.RemoveByTagAsync(EditorTag(websiteId), ct);
    }

    /// <summary>
    /// The website changed as a whole (settings, publish, unpublish, domain, delete): its editor
    /// entries and the entry of each of its pages (pages carry the publish state).
    /// </summary>
    public static async Task InvalidateWebsiteAsync(ICacheService? cache, Website website, CancellationToken ct)
    {
        if (cache is null)
        {
            return;
        }

        await cache.RemoveByTagAsync(EditorTag(website.Id), ct);
        foreach (var page in website.Pages)
        {
            await cache.RemoveByTagAsync(PageTag(page.Id), ct);
        }
    }
}

/// <summary>Cached lookup result; a null value means "not found".</summary>
public sealed record CachedValue<T>(T? Value) where T : class;
