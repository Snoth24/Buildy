using System.Data;
using Buildy.BuildingBlocks.Infrastructure.Persistence;
using Buildy.Modules.Sites.Application.Abstractions;
using Buildy.Modules.Sites.Application.Contracts;
using Buildy.Modules.Sites.Application.Mappings;
using Dapper;

namespace Buildy.Modules.Sites.Infrastructure.Persistence;

/// <summary>
/// Dapper read queries for Sites listings, dashboard, pages, and global template catalog.
/// Every tenant-scoped query explicitly filters by @TenantId.
/// </summary>
public sealed class DapperSitesReadQueries(IDbConnectionFactory connectionFactory) : ISitesReadQueries
{
    public async Task<PaginatedResult<WebsiteListItemDto>> ListWebsitesAsync(
        Guid tenantId,
        int page,
        int pageSize,
        string? search,
        string? status,
        CancellationToken ct = default)
    {
        using var connection = await OpenAsync(ct);

        const string countSql = """
            SELECT COUNT(1)
            FROM sites.Websites
            WHERE TenantId = @TenantId
              AND (@Search IS NULL OR Name LIKE @SearchPattern OR Slug LIKE @SearchPattern)
              AND (@Status IS NULL OR LOWER(Status) = LOWER(@Status));
            """;

        const string itemsSql = """
            SELECT
                w.Id,
                w.TenantId,
                w.Name,
                w.Slug,
                w.Description,
                w.TemplateId,
                LOWER(w.Status) AS Status,
                w.PublishedUrl,
                w.CustomDomain,
                LOWER(w.CustomDomainStatus) AS CustomDomainStatus,
                LOWER(w.SslStatus) AS SslStatus,
                (SELECT COUNT(1) FROM sites.Pages p WHERE p.WebsiteId = w.Id AND p.TenantId = w.TenantId) AS PagesCount,
                w.CreatedAtUtc,
                w.UpdatedAtUtc,
                w.PublishedAtUtc
            FROM sites.Websites w
            WHERE w.TenantId = @TenantId
              AND (@Search IS NULL OR w.Name LIKE @SearchPattern OR w.Slug LIKE @SearchPattern)
              AND (@Status IS NULL OR LOWER(w.Status) = LOWER(@Status))
            ORDER BY w.UpdatedAtUtc DESC
            OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY;
            """;

        var parameters = new
        {
            TenantId = tenantId,
            Search = string.IsNullOrWhiteSpace(search) ? null : search.Trim(),
            SearchPattern = string.IsNullOrWhiteSpace(search) ? null : $"%{search.Trim()}%",
            Status = string.IsNullOrWhiteSpace(status) ? null : status.Trim(),
            Offset = (page - 1) * pageSize,
            PageSize = pageSize
        };

        var totalItems = await connection.ExecuteScalarAsync<int>(new CommandDefinition(countSql, parameters, cancellationToken: ct));
        var items = (await connection.QueryAsync<WebsiteListItemDto>(new CommandDefinition(itemsSql, parameters, cancellationToken: ct))).ToList();
        var totalPages = totalItems == 0 ? 1 : (int)Math.Ceiling(totalItems / (double)pageSize);

        return new PaginatedResult<WebsiteListItemDto>(items, page, pageSize, totalItems, totalPages);
    }

    public async Task<WebsiteDto?> GetWebsiteByIdAsync(Guid tenantId, Guid websiteId, CancellationToken ct = default)
    {
        using var connection = await OpenAsync(ct);

        const string websiteSql = """
            SELECT
                Id, TenantId, Name, Slug, Description, TemplateId,
                LOWER(Status) AS Status, PublishedUrl, CustomDomain,
                LOWER(CustomDomainStatus) AS CustomDomainStatus,
                LOWER(SslStatus) AS SslStatus,
                GlobalStylesJson, SeoJson, SettingsJson, WhatsAppJson,
                CreatedAtUtc, UpdatedAtUtc, PublishedAtUtc
            FROM sites.Websites
            WHERE TenantId = @TenantId AND Id = @WebsiteId;
            """;

        const string pagesSql = """
            SELECT
                p.Id,
                p.Title,
                p.Slug,
                p.[Order],
                p.IsHome,
                p.IsPublished,
                (SELECT COUNT(1) FROM sites.Sections s WHERE s.PageId = p.Id AND s.TenantId = p.TenantId) AS SectionsCount,
                p.UpdatedAtUtc
            FROM sites.Pages p
            WHERE p.TenantId = @TenantId AND p.WebsiteId = @WebsiteId
            ORDER BY p.[Order];
            """;

        var parameters = new { TenantId = tenantId, WebsiteId = websiteId };
        var row = await connection.QuerySingleOrDefaultAsync<WebsiteRow>(new CommandDefinition(websiteSql, parameters, cancellationToken: ct));
        if (row is null)
        {
            return null;
        }

        var pages = (await connection.QueryAsync<PageSummaryDto>(new CommandDefinition(pagesSql, parameters, cancellationToken: ct))).ToList();
        return new WebsiteDto(
            row.Id,
            row.TenantId,
            row.Name,
            row.Slug,
            row.Description,
            row.TemplateId,
            row.Status,
            row.PublishedUrl,
            row.CustomDomain,
            row.CustomDomainStatus,
            row.SslStatus,
            row.GlobalStylesJson,
            row.SeoJson,
            row.SettingsJson,
            row.WhatsAppJson,
            row.CreatedAtUtc,
            row.UpdatedAtUtc,
            row.PublishedAtUtc,
            pages);
    }

    public async Task<bool> IsSlugAvailableAsync(Guid tenantId, string slug, Guid? excludeWebsiteId, CancellationToken ct = default)
    {
        using var connection = await OpenAsync(ct);

        // The slug is the public free subdomain, so availability is checked across all tenants.
        // Only a boolean is returned; the excluded website must belong to the caller's tenant.
        const string sql = """
            SELECT COUNT(1)
            FROM sites.Websites
            WHERE Slug = @Slug
              AND NOT (@ExcludeWebsiteId IS NOT NULL AND Id = @ExcludeWebsiteId AND TenantId = @TenantId);
            """;

        var count = await connection.ExecuteScalarAsync<int>(
            new CommandDefinition(sql, new { TenantId = tenantId, Slug = slug, ExcludeWebsiteId = excludeWebsiteId }, cancellationToken: ct));

        return count == 0;
    }

    public async Task<SitesDashboardStatsDto> GetDashboardStatsAsync(Guid tenantId, CancellationToken ct = default)
    {
        using var connection = await OpenAsync(ct);

        const string sql = """
            SELECT
                (SELECT COUNT(1) FROM sites.Websites WHERE TenantId = @TenantId) AS TotalWebsites,
                (SELECT COUNT(1) FROM sites.Websites WHERE TenantId = @TenantId AND Status = 'Published') AS PublishedWebsites,
                (SELECT COUNT(1) FROM sites.Websites WHERE TenantId = @TenantId AND Status <> 'Published') AS DraftWebsites,
                (SELECT COUNT(1) FROM sites.Leads WHERE TenantId = @TenantId) AS TotalLeads,
                (SELECT COUNT(1) FROM sites.MediaFiles WHERE TenantId = @TenantId) AS TotalMediaFiles,
                (SELECT COALESCE(SUM(SizeBytes), 0) FROM sites.MediaFiles WHERE TenantId = @TenantId) AS TotalMediaBytes;
            """;

        return await connection.QuerySingleAsync<SitesDashboardStatsDto>(
            new CommandDefinition(sql, new { TenantId = tenantId }, cancellationToken: ct));
    }

    public async Task<IReadOnlyList<TemplateDto>> GetTemplateCatalogAsync(string? category, CancellationToken ct = default)
    {
        using var connection = await OpenAsync(ct);

        const string sql = """
            SELECT
                Id, Name, DisplayName, Description, Category, TagsJson,
                PreviewImageUrl, ThumbnailUrl, GlobalStylesJson, SeoDefaultsJson,
                PagesJson, IsSystem, Version
            FROM sites.Templates
            WHERE IsActive = 1
              AND (@Category IS NULL OR LOWER(Category) = LOWER(@Category))
            ORDER BY DisplayName;
            """;

        var items = await connection.QueryAsync<TemplateDto>(
            new CommandDefinition(sql, new { Category = string.IsNullOrWhiteSpace(category) ? null : category.Trim() }, cancellationToken: ct));

        return items.ToList();
    }

    public async Task<IReadOnlyList<PageDto>> GetPagesByWebsiteAsync(Guid tenantId, Guid websiteId, CancellationToken ct = default)
    {
        using var connection = await OpenAsync(ct);

        const string pagesSql = """
            SELECT
                Id, WebsiteId, Title, Slug, Description, [Order],
                IsHome, IsPublished, SeoTitle, SeoDescription, SeoKeywords, NoIndex,
                CreatedAtUtc, UpdatedAtUtc, PublishedAtUtc, OgImageUrl
            FROM sites.Pages
            WHERE TenantId = @TenantId AND WebsiteId = @WebsiteId
            ORDER BY [Order];
            """;

        const string sectionsSql = """
            SELECT
                s.Id, s.PageId, s.Type, s.[Order], s.Name, s.PropsJson, s.StylesJson, s.IsVisible,
                s.CreatedAtUtc, s.UpdatedAtUtc
            FROM sites.Sections s
            INNER JOIN sites.Pages p ON p.Id = s.PageId
            WHERE s.TenantId = @TenantId AND p.TenantId = @TenantId AND p.WebsiteId = @WebsiteId
            ORDER BY s.[Order];
            """;

        var parameters = new { TenantId = tenantId, WebsiteId = websiteId };
        var pageRows = (await connection.QueryAsync<PageRow>(new CommandDefinition(pagesSql, parameters, cancellationToken: ct))).ToList();
        var sectionRows = (await connection.QueryAsync<SectionRow>(new CommandDefinition(sectionsSql, parameters, cancellationToken: ct))).Select(ToDto).ToList();

        var sectionsByPage = sectionRows.GroupBy(s => s.PageId).ToDictionary(g => g.Key, g => (IReadOnlyList<SectionDto>)g.ToList());

        return pageRows.Select(p => new PageDto(
            p.Id,
            p.WebsiteId,
            p.Title,
            p.Slug,
            p.Description,
            p.Order,
            p.IsHome,
            p.IsPublished,
            p.SeoTitle,
            p.SeoDescription,
            p.SeoKeywords,
            p.NoIndex,
            p.CreatedAtUtc,
            p.UpdatedAtUtc,
            p.PublishedAtUtc,
            sectionsByPage.TryGetValue(p.Id, out var secs) ? secs : [], p.OgImageUrl)).ToList();
    }

    public async Task<PageDto?> GetPageByIdAsync(Guid tenantId, Guid pageId, CancellationToken ct = default)
    {
        using var connection = await OpenAsync(ct);

        const string pageSql = """
            SELECT
                Id, WebsiteId, Title, Slug, Description, [Order],
                IsHome, IsPublished, SeoTitle, SeoDescription, SeoKeywords, NoIndex,
                CreatedAtUtc, UpdatedAtUtc, PublishedAtUtc, OgImageUrl
            FROM sites.Pages
            WHERE TenantId = @TenantId AND Id = @PageId;
            """;

        const string sectionsSql = """
            SELECT
                Id, PageId, Type, [Order], Name, PropsJson, StylesJson, IsVisible,
                CreatedAtUtc, UpdatedAtUtc
            FROM sites.Sections
            WHERE TenantId = @TenantId AND PageId = @PageId
            ORDER BY [Order];
            """;

        var parameters = new { TenantId = tenantId, PageId = pageId };
        var p = await connection.QuerySingleOrDefaultAsync<PageRow>(new CommandDefinition(pageSql, parameters, cancellationToken: ct));
        if (p is null)
        {
            return null;
        }

        var sections = (await connection.QueryAsync<SectionRow>(new CommandDefinition(sectionsSql, parameters, cancellationToken: ct))).Select(ToDto).ToList();
        return new PageDto(
            p.Id, p.WebsiteId, p.Title, p.Slug, p.Description, p.Order,
            p.IsHome, p.IsPublished, p.SeoTitle, p.SeoDescription, p.SeoKeywords, p.NoIndex,
            p.CreatedAtUtc, p.UpdatedAtUtc, p.PublishedAtUtc, sections, p.OgImageUrl);
    }

    private async Task<IDbConnection> OpenAsync(CancellationToken ct)
    {
        var connection = connectionFactory.CreateConnection();
        if (connection is System.Data.Common.DbConnection dbConnection && dbConnection.State != ConnectionState.Open)
        {
            await dbConnection.OpenAsync(ct);
        }
        else if (connection.State != ConnectionState.Open)
        {
            connection.Open();
        }
        return connection;
    }

    private sealed record WebsiteRow(
        Guid Id,
        Guid TenantId,
        string Name,
        string Slug,
        string? Description,
        Guid? TemplateId,
        string Status,
        string? PublishedUrl,
        string? CustomDomain,
        string CustomDomainStatus,
        string SslStatus,
        string GlobalStylesJson,
        string SeoJson,
        string SettingsJson,
        string WhatsAppJson,
        DateTimeOffset CreatedAtUtc,
        DateTimeOffset UpdatedAtUtc,
        DateTimeOffset? PublishedAtUtc);

    private static SectionDto ToDto(SectionRow s) =>
        new(s.Id, s.PageId, s.Type, s.Order, s.Name, JsonObjects.Parse(s.PropsJson), JsonObjects.Parse(s.StylesJson),
            s.IsVisible, s.CreatedAtUtc, s.UpdatedAtUtc);

    private sealed record SectionRow(
        Guid Id,
        Guid PageId,
        string Type,
        int Order,
        string? Name,
        string PropsJson,
        string StylesJson,
        bool IsVisible,
        DateTimeOffset CreatedAtUtc,
        DateTimeOffset UpdatedAtUtc);

    private sealed record PageRow(
        Guid Id,
        Guid WebsiteId,
        string Title,
        string Slug,
        string? Description,
        int Order,
        bool IsHome,
        bool IsPublished,
        string SeoTitle,
        string SeoDescription,
        string SeoKeywords,
        bool NoIndex,
        DateTimeOffset CreatedAtUtc,
        DateTimeOffset UpdatedAtUtc,
        DateTimeOffset? PublishedAtUtc,
        string? OgImageUrl);
}
