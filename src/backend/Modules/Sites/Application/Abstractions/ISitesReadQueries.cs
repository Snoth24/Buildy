using Buildy.Modules.Sites.Application.Contracts;

namespace Buildy.Modules.Sites.Application.Abstractions;

/// <summary>
/// Read-only Dapper query service. Every tenant-scoped query must explicitly filter by TenantId.
/// </summary>
public interface ISitesReadQueries
{
    Task<PaginatedResult<WebsiteListItemDto>> ListWebsitesAsync(
        Guid tenantId,
        int page,
        int pageSize,
        string? search,
        string? status,
        CancellationToken ct = default);

    Task<WebsiteDto?> GetWebsiteByIdAsync(Guid tenantId, Guid websiteId, CancellationToken ct = default);

    Task<bool> IsSlugAvailableAsync(Guid tenantId, string slug, Guid? excludeWebsiteId, CancellationToken ct = default);

    Task<SitesDashboardStatsDto> GetDashboardStatsAsync(Guid tenantId, CancellationToken ct = default);

    Task<IReadOnlyList<TemplateDto>> GetTemplateCatalogAsync(string? category, CancellationToken ct = default);

    Task<IReadOnlyList<PageDto>> GetPagesByWebsiteAsync(Guid tenantId, Guid websiteId, CancellationToken ct = default);

    Task<PageDto?> GetPageByIdAsync(Guid tenantId, Guid pageId, CancellationToken ct = default);
}
