using Buildy.BuildingBlocks.Application.Contracts;
using Buildy.BuildingBlocks.Application.CQRS;
using Buildy.BuildingBlocks.Domain.MultiTenancy;
using Buildy.BuildingBlocks.Domain.Security;
using Buildy.BuildingBlocks.SharedKernel.Domain;
using Buildy.Modules.Sites.Application.Abstractions;
using Buildy.Modules.Sites.Application.Content;
using Buildy.Modules.Sites.Application.Contracts;
using Buildy.Modules.Sites.Application.Mappings;
using Buildy.Modules.Sites.Domain.Errors;
using Buildy.Modules.Sites.Domain.ValueObjects;

namespace Buildy.Modules.Sites.Application.UseCases.Websites;

public sealed record DuplicateWebsiteCommand(
    Guid SourceWebsiteId,
    string Name,
    string Slug) : ICommand<Result<WebsiteDto>>;

public sealed class DuplicateWebsiteHandler(
    ICurrentTenant currentTenant,
    ISitesRepository repository,
    IPlanLimitService planLimitService,
    IAuditLogger auditLogger) : ICommandHandler<DuplicateWebsiteCommand, Result<WebsiteDto>>
{
    public async Task<Result<WebsiteDto>> Handle(DuplicateWebsiteCommand command, CancellationToken cancellationToken)
    {
        if (currentTenant.TenantId is null || currentTenant.TenantId == Guid.Empty)
        {
            return Result<WebsiteDto>.Failure(SiteErrors.TenantRequired);
        }

        if (await SitePlanLimits.CheckNewWebsiteAsync(planLimitService, cancellationToken) is { } websiteLimit)
        {
            return Result<WebsiteDto>.Failure(websiteLimit);
        }

        var source = await repository.GetWebsiteWithPagesAsync(command.SourceWebsiteId, cancellationToken);
        if (source is null)
        {
            return Result<WebsiteDto>.Failure(SiteErrors.WebsiteNotFound);
        }

        var cleanSlug = SlugHelper.Normalize(string.IsNullOrWhiteSpace(command.Slug) ? command.Name : command.Slug);
        if (!SlugHelper.IsValidWebsiteSlug(cleanSlug))
        {
            return Result<WebsiteDto>.Failure(SiteErrors.InvalidSlug);
        }

        if (await repository.WebsiteSlugExistsAsync(cleanSlug, null, cancellationToken))
        {
            return Result<WebsiteDto>.Failure(SiteErrors.SlugAlreadyInUse);
        }

        var duplicateResult = source.Duplicate(SectionContentSanitizer.SanitizeText(command.Name), cleanSlug);
        if (duplicateResult.IsFailure)
        {
            return Result<WebsiteDto>.Failure(duplicateResult.Error!);
        }

        var clone = duplicateResult.Value!;
        if (await SitePlanLimits.CheckPagesAsync(planLimitService, clone.Id, clone.Pages.Count, cancellationToken) is { } pagesLimit)
        {
            return Result<WebsiteDto>.Failure(pagesLimit);
        }

        // The copy keeps the canvas objects: they count against the new website's ObjectsPerWebsite.
        var objects = CanvasContent.CountObjects(clone);
        if (await SitePlanLimits.ReserveObjectsAsync(planLimitService, clone.Id, objects, cancellationToken) is { } objectsLimit)
        {
            return Result<WebsiteDto>.Failure(objectsLimit);
        }

        try
        {
            await repository.AddWebsiteAsync(clone, cancellationToken);
            await repository.SaveChangesAsync(cancellationToken);
        }
        catch
        {
            await SitePlanLimits.ReleaseObjectsAsync(planLimitService, clone.Id, objects, CancellationToken.None);
            throw;
        }

        await SitePlanLimits.RegisterNewWebsiteAsync(planLimitService, clone.Id, clone.Pages.Count, cancellationToken);

        await auditLogger.LogAsync(
            new AuditEntry(
                AuditActions.SiteDuplicated,
                "Website",
                clone.Id.ToString(),
                new Dictionary<string, string> { ["sourceWebsiteId"] = source.Id.ToString() }),
            cancellationToken);

        return Result<WebsiteDto>.Success(SiteDtoMapper.ToDto(clone));
    }
}
