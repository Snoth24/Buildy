using Buildy.BuildingBlocks.Application.Contracts;
using Buildy.BuildingBlocks.Application.CQRS;
using Buildy.BuildingBlocks.Domain.MultiTenancy;
using Buildy.BuildingBlocks.SharedKernel.Domain;
using Buildy.Modules.Sites.Application.Abstractions;
using Buildy.Modules.Sites.Application.Content;
using Buildy.Modules.Sites.Domain.Errors;

namespace Buildy.Modules.Sites.Application.UseCases.Pages;

/// <summary>Canvas objects (Stencils) used by a website against the plan's ObjectsPerWebsite.</summary>
/// <param name="Current">Objects saved in every page of the website.</param>
/// <param name="Limit">The plan's limit; null when the plan does not configure one.</param>
/// <param name="PlanName">Display name of the tenant's effective plan.</param>
/// <param name="CanAdd">False when the website is at or over the limit (e.g. after a plan change).</param>
public sealed record CanvasObjectUsageDto(Guid WebsiteId, int Current, int? Limit, string? PlanName, bool CanAdd);

public sealed record GetCanvasObjectUsageQuery(Guid WebsiteId) : IQuery<Result<CanvasObjectUsageDto>>;

/// <summary>
/// Usage for the editor counter. The count comes from the saved pages (the real usage); the limit and
/// plan name come from Billing. The tenant is the authenticated one: another tenant's website is not found.
/// </summary>
public sealed class GetCanvasObjectUsageHandler(
    ICurrentTenant currentTenant,
    ISitesRepository repository,
    IPlanLimitService planLimitService) : IQueryHandler<GetCanvasObjectUsageQuery, Result<CanvasObjectUsageDto>>
{
    public async Task<Result<CanvasObjectUsageDto>> Handle(GetCanvasObjectUsageQuery query, CancellationToken cancellationToken)
    {
        if (currentTenant.TenantId is null || currentTenant.TenantId == Guid.Empty)
        {
            return Result<CanvasObjectUsageDto>.Failure(SiteErrors.TenantRequired);
        }

        var website = await repository.GetWebsiteWithPagesAsync(query.WebsiteId, cancellationToken);
        if (website is null)
        {
            return Result<CanvasObjectUsageDto>.Failure(SiteErrors.WebsiteNotFound);
        }

        var current = CanvasContent.CountObjects(website);
        var check = await planLimitService.CheckScopedAsync(
            PlanLimit.ObjectsPerWebsite,
            SitePlanLimits.ObjectsScope(website.Id),
            0,
            cancellationToken);
        int? limit = check.Max == int.MaxValue ? null : check.Max;

        return Result<CanvasObjectUsageDto>.Success(
            new CanvasObjectUsageDto(website.Id, current, limit, check.PlanName, limit is null || current < limit));
    }
}
