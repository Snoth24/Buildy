using Buildy.BuildingBlocks.Application.Caching;
using Buildy.BuildingBlocks.Application.CQRS;
using Buildy.BuildingBlocks.Domain.MultiTenancy;
using Buildy.BuildingBlocks.SharedKernel.Domain;
using Buildy.Modules.Sites.Application.Abstractions;
using Buildy.Modules.Sites.Application.Caching;
using Buildy.Modules.Sites.Application.Contracts;
using Buildy.Modules.Sites.Domain.Errors;
using Buildy.Modules.Sites.Domain.ValueObjects;

namespace Buildy.Modules.Sites.Application.UseCases.Websites;

public sealed record GetWebsitesQuery(
    int Page = 1,
    int PageSize = 20,
    string? Search = null,
    string? Status = null) : IQuery<Result<PaginatedResult<WebsiteListItemDto>>>;

public sealed record GetWebsiteByIdQuery(Guid WebsiteId) : IQuery<Result<WebsiteDto>>;

public sealed record CheckSlugAvailabilityQuery(string Slug, Guid? ExcludeWebsiteId = null)
    : IQuery<Result<SlugAvailabilityDto>>;

public sealed record SlugAvailabilityDto(bool Available, string Slug);

public sealed record GetDashboardStatsQuery : IQuery<Result<SitesDashboardStatsDto>>;

public sealed record GetTemplateCatalogQuery(string? Category = null)
    : IQuery<Result<IReadOnlyList<TemplateDto>>>;

public sealed class GetWebsitesHandler(
    ICurrentTenant currentTenant,
    ISitesReadQueries readQueries)
    : IQueryHandler<GetWebsitesQuery, Result<PaginatedResult<WebsiteListItemDto>>>
{
    public async Task<Result<PaginatedResult<WebsiteListItemDto>>> Handle(
        GetWebsitesQuery query,
        CancellationToken cancellationToken)
    {
        if (currentTenant.TenantId is not Guid tenantId || tenantId == Guid.Empty)
        {
            return Result<PaginatedResult<WebsiteListItemDto>>.Failure(SiteErrors.TenantRequired);
        }

        var page = Math.Max(1, query.Page);
        var pageSize = Math.Clamp(query.PageSize, 1, 100);
        var result = await readQueries.ListWebsitesAsync(tenantId, page, pageSize, query.Search, query.Status, cancellationToken);
        return Result<PaginatedResult<WebsiteListItemDto>>.Success(result);
    }
}

public sealed class GetWebsiteByIdHandler(
    ICurrentTenant currentTenant,
    ISitesReadQueries readQueries,
    ICacheService? cache = null)
    : IQueryHandler<GetWebsiteByIdQuery, Result<WebsiteDto>>
{
    public async Task<Result<WebsiteDto>> Handle(GetWebsiteByIdQuery query, CancellationToken cancellationToken)
    {
        if (currentTenant.TenantId is not Guid tenantId || tenantId == Guid.Empty)
        {
            return Result<WebsiteDto>.Failure(SiteErrors.TenantRequired);
        }

        var site = await SitesCache.GetOrLoadAsync(
            cache,
            SitesCache.WebsiteConfigKey(query.WebsiteId),
            [SitesCache.EditorTag(query.WebsiteId)],
            ct => readQueries.GetWebsiteByIdAsync(tenantId, query.WebsiteId, ct),
            cancellationToken);
        return site is not null
            ? Result<WebsiteDto>.Success(site)
            : Result<WebsiteDto>.Failure(SiteErrors.WebsiteNotFound);
    }
}

public sealed class CheckSlugAvailabilityHandler(
    ICurrentTenant currentTenant,
    ISitesReadQueries readQueries)
    : IQueryHandler<CheckSlugAvailabilityQuery, Result<SlugAvailabilityDto>>
{
    public async Task<Result<SlugAvailabilityDto>> Handle(
        CheckSlugAvailabilityQuery query,
        CancellationToken cancellationToken)
    {
        if (currentTenant.TenantId is not Guid tenantId || tenantId == Guid.Empty)
        {
            return Result<SlugAvailabilityDto>.Failure(SiteErrors.TenantRequired);
        }

        var cleanSlug = SlugHelper.Normalize(query.Slug);
        if (!SlugHelper.IsValidWebsiteSlug(cleanSlug))
        {
            return Result<SlugAvailabilityDto>.Success(new SlugAvailabilityDto(false, cleanSlug));
        }

        var available = await readQueries.IsSlugAvailableAsync(tenantId, cleanSlug, query.ExcludeWebsiteId, cancellationToken);
        return Result<SlugAvailabilityDto>.Success(new SlugAvailabilityDto(available, cleanSlug));
    }
}

public sealed class GetDashboardStatsHandler(
    ICurrentTenant currentTenant,
    ISitesReadQueries readQueries)
    : IQueryHandler<GetDashboardStatsQuery, Result<SitesDashboardStatsDto>>
{
    public async Task<Result<SitesDashboardStatsDto>> Handle(
        GetDashboardStatsQuery query,
        CancellationToken cancellationToken)
    {
        if (currentTenant.TenantId is not Guid tenantId || tenantId == Guid.Empty)
        {
            return Result<SitesDashboardStatsDto>.Failure(SiteErrors.TenantRequired);
        }

        var stats = await readQueries.GetDashboardStatsAsync(tenantId, cancellationToken);
        return Result<SitesDashboardStatsDto>.Success(stats);
    }
}

public sealed class GetTemplateCatalogHandler(ISitesReadQueries readQueries, ICacheService? cache = null)
    : IQueryHandler<GetTemplateCatalogQuery, Result<IReadOnlyList<TemplateDto>>>
{
    public async Task<Result<IReadOnlyList<TemplateDto>>> Handle(
        GetTemplateCatalogQuery query,
        CancellationToken cancellationToken)
    {
        // Same catalog for every tenant: global entry, refreshed by the "sites:templates" tag or after an hour.
        // Only well-formed categories get an entry: the query string must not grow the global cache.
        var templates = cache is null || !SitesCache.IsCacheableCategory(query.Category)
            ? await readQueries.GetTemplateCatalogAsync(query.Category, cancellationToken)
            : await cache.GetOrCreateAsync(
                SitesCache.TemplatesKey(query.Category),
                async ct => await readQueries.GetTemplateCatalogAsync(query.Category, ct),
                SitesCache.GlobalOptions,
                [SitesCache.TemplatesTag],
                cancellationToken);
        return Result<IReadOnlyList<TemplateDto>>.Success(templates);
    }
}
