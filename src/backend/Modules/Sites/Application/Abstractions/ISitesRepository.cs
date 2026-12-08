using Buildy.Modules.Sites.Domain.Entities;

namespace Buildy.Modules.Sites.Application.Abstractions;

public interface ISitesRepository
{
    Task<Website?> GetWebsiteAsync(Guid websiteId, CancellationToken ct = default);
    Task<Website?> GetWebsiteWithPagesAsync(Guid websiteId, CancellationToken ct = default);
    Task<Page?> GetPageWithSectionsAsync(Guid pageId, CancellationToken ct = default);
    Task<Template?> GetTemplateAsync(Guid templateId, CancellationToken ct = default);
    Task<IReadOnlyList<MediaFile>> ListMediaFilesAsync(Guid? websiteId, int page, int pageSize, CancellationToken ct = default);
    Task<int> CountMediaFilesAsync(Guid? websiteId, CancellationToken ct = default);
    Task<MediaFile?> GetMediaFileAsync(Guid mediaFileId, CancellationToken ct = default);
    Task<MediaFile?> GetPublicMediaFileAsync(Guid mediaFileId, CancellationToken ct = default);
    Task AddMediaFileAsync(MediaFile mediaFile, CancellationToken ct = default);
    void RemoveMediaFile(MediaFile mediaFile);
    Task<IReadOnlyList<Lead>> ListLeadsAsync(Guid? websiteId, int page, int pageSize, CancellationToken ct = default);
    Task<Lead?> GetLeadAsync(Guid leadId, CancellationToken ct = default);
    Task<int> CountLeadsAsync(Guid? websiteId, CancellationToken ct = default);
    Task<int> CountLeadsForFormAsync(Guid formId, CancellationToken ct = default);
    Task AddLeadAsync(Lead lead, CancellationToken ct = default);

    /// <summary>
    /// True when any website, of any tenant, already uses the slug: the slug is the public
    /// free subdomain, so it must be unique across the platform. Only a boolean leaves the module.
    /// </summary>
    Task<bool> WebsiteSlugExistsAsync(string slug, Guid? excludeWebsiteId = null, CancellationToken ct = default);

    /// <summary>True when another website, of any tenant, already uses the custom domain.</summary>
    Task<bool> CustomDomainExistsAsync(string domain, Guid? excludeWebsiteId = null, CancellationToken ct = default);

    /// <summary>
    /// Public host resolution, across tenants: the website served by a free subdomain slug or by a
    /// verified custom domain. Only the id leaves the query.
    /// </summary>
    Task<Guid?> FindWebsiteIdForHostAsync(string? slug, string? customDomain, CancellationToken ct = default);

    /// <summary>The frozen published content of a website, or null when it is not published.</summary>
    Task<PublishedSiteRecord?> GetPublishedSnapshotAsync(Guid websiteId, CancellationToken ct = default);

    Task<int> CountTenantWebsitesAsync(CancellationToken ct = default);
    Task AddWebsiteAsync(Website website, CancellationToken ct = default);
    void RemoveWebsite(Website website);

    /// <exception cref="SitesConcurrencyException">A concurrency token changed since the entity was read.</exception>
    Task SaveChangesAsync(CancellationToken ct = default);
}

/// <param name="VerifiedCustomDomain">The custom domain when verified: it becomes the canonical host.</param>
public sealed record PublishedSiteRecord(Guid WebsiteId, Guid TenantId, string SnapshotJson, string Slug, string? VerifiedCustomDomain);

/// <summary>Raised when a save loses an optimistic concurrency check (e.g. page edited in another session).</summary>
public sealed class SitesConcurrencyException(Exception inner)
    : Exception("The resource was modified by another session.", inner);
