using System.Text.Json;
using Buildy.BuildingBlocks.Application.Caching;
using Buildy.BuildingBlocks.Application.Contracts;
using Buildy.BuildingBlocks.Application.CQRS;
using Buildy.BuildingBlocks.Domain.MultiTenancy;
using Buildy.BuildingBlocks.SharedKernel.Domain;
using Buildy.Modules.Sites.Application.Abstractions;
using Buildy.Modules.Sites.Application.Caching;
using Buildy.Modules.Sites.Application.Content;
using Buildy.Modules.Sites.Application.Contracts;
using Buildy.Modules.Sites.Application.Mappings;
using Buildy.Modules.Sites.Domain.Constants;
using Buildy.Modules.Sites.Domain.Entities;
using Buildy.Modules.Sites.Domain.Errors;

namespace Buildy.Modules.Sites.Application.UseCases.Pages;

public sealed record CreatePageCommand(
    Guid WebsiteId,
    string Title,
    string? Slug,
    string? Description,
    bool IsHome = false) : ICommand<Result<PageDto>>;

/// <param name="Id">
/// Existing section id to update in place. Unknown or foreign ids (including client-generated
/// ones for new sections) create a new section with a server-generated id.
/// </param>
public sealed record SectionInput(
    string Type,
    string? Name,
    string? PropsJson,
    string? StylesJson,
    bool IsVisible = true,
    string? Id = null);

/// <param name="ExpectedUpdatedAt">
/// Version (page.updatedAtUtc) the client edited. When set and the page changed since, the save
/// is rejected with <see cref="SiteErrors.PageVersionConflict"/>.
/// </param>
public sealed record SavePageSectionsCommand(
    Guid PageId,
    IReadOnlyList<SectionInput> Sections,
    DateTimeOffset? ExpectedUpdatedAt = null) : ICommand<Result<PageDto>>;

public sealed record GetWebsitePagesQuery(Guid WebsiteId) : IQuery<Result<IReadOnlyList<PageDto>>>;

public sealed record GetPageByIdQuery(Guid PageId) : IQuery<Result<PageDto>>;

public sealed class CreatePageHandler(
    ICurrentTenant currentTenant,
    ISitesRepository repository,
    IPlanLimitService planLimitService,
    ICacheService? cache = null) : ICommandHandler<CreatePageCommand, Result<PageDto>>
{
    public async Task<Result<PageDto>> Handle(CreatePageCommand command, CancellationToken cancellationToken)
    {
        if (currentTenant.TenantId is null || currentTenant.TenantId == Guid.Empty)
        {
            return Result<PageDto>.Failure(SiteErrors.TenantRequired);
        }

        var website = await repository.GetWebsiteWithPagesAsync(command.WebsiteId, cancellationToken);
        if (website is null)
        {
            return Result<PageDto>.Failure(SiteErrors.WebsiteNotFound);
        }

        if (await SitePlanLimits.CheckPagesAsync(planLimitService, website.Id, 1, cancellationToken) is { } limitError)
        {
            return Result<PageDto>.Failure(limitError);
        }

        var pageResult = website.AddPage(
            SectionContentSanitizer.SanitizeText(command.Title),
            command.Slug,
            command.IsHome,
            SectionContentSanitizer.SanitizeOptionalText(command.Description));
        if (pageResult.IsFailure)
        {
            return Result<PageDto>.Failure(pageResult.Error!);
        }

        await repository.SaveChangesAsync(cancellationToken);
        await SitePlanLimits.RegisterPagesAsync(planLimitService, website.Id, 1, cancellationToken);
        await SitesCache.InvalidatePageAsync(cache, website.Id, pageResult.Value!.Id, cancellationToken);
        return Result<PageDto>.Success(SiteDtoMapper.ToDto(pageResult.Value!));
    }
}

/// <summary>
/// Saves the sections of a page. Canvas sections (Stencils) are validated by <see cref="CanvasContent"/>,
/// and the change in their number of objects is applied to the website's ObjectsPerWebsite usage:
/// added objects are reserved before saving (rejected over the limit), removed ones are released after.
/// A save that does not add objects is never blocked, so a website left over the limit by a plan
/// change can still be edited and cleaned up.
/// </summary>
public sealed class SavePageSectionsHandler(
    ICurrentTenant currentTenant,
    ISitesRepository repository,
    IPlanLimitService planLimitService,
    ICacheService? cache = null) : ICommandHandler<SavePageSectionsCommand, Result<PageDto>>
{
    public const int MaxSectionsPerPage = 100;

    /// <summary>Clients may round version timestamps to milliseconds (JavaScript dates).</summary>
    private static readonly TimeSpan VersionTolerance = TimeSpan.FromMilliseconds(1);

    public async Task<Result<PageDto>> Handle(SavePageSectionsCommand command, CancellationToken cancellationToken)
    {
        if (currentTenant.TenantId is not Guid tenantId || tenantId == Guid.Empty)
        {
            return Result<PageDto>.Failure(SiteErrors.TenantRequired);
        }

        if (command.Sections.Count > MaxSectionsPerPage)
        {
            return Result<PageDto>.Failure(SiteErrors.TooManySections);
        }

        var drafts = new List<SectionDraft>(command.Sections.Count);
        var objectsAfter = 0;
        foreach (var input in command.Sections)
        {
            if (!SectionTypes.IsValid(input.Type))
            {
                return Result<PageDto>.Failure(SiteErrors.InvalidSectionType);
            }

            string props;
            if (string.Equals(input.Type, SectionTypes.Canvas, StringComparison.OrdinalIgnoreCase))
            {
                if (!CanvasContent.TryNormalize(input.PropsJson, out props, out var objectCount, out var canvasError))
                {
                    return Result<PageDto>.Failure(SiteErrors.InvalidCanvasContent(canvasError!));
                }

                objectsAfter += objectCount;
            }
            else if (!SectionContentSanitizer.TrySanitizeProps(input.PropsJson, out props))
            {
                return Result<PageDto>.Failure(SiteErrors.InvalidSectionContent);
            }

            if (!SectionContentSanitizer.TrySanitizeStyles(input.StylesJson, out var styles))
            {
                return Result<PageDto>.Failure(SiteErrors.InvalidSectionContent);
            }

            if (input.Type == SectionTypes.Form)
            {
                using var propsDocument = JsonDocument.Parse(props);
                if (!SiteFormDefinition.TryParse(propsDocument.RootElement, out _))
                {
                    return Result<PageDto>.Failure(SiteErrors.InvalidFormDefinition);
                }
            }

            var name = string.IsNullOrWhiteSpace(input.Name) ? null : SectionContentSanitizer.SanitizeText(input.Name);
            if (name is { Length: > 120 })
            {
                name = name[..120];
            }

            drafts.Add(new SectionDraft(
                Guid.TryParse(input.Id, out var id) ? id : null,
                input.Type,
                name,
                props,
                styles,
                input.IsVisible));
        }

        var page = await repository.GetPageWithSectionsAsync(command.PageId, cancellationToken);
        if (page is null)
        {
            return Result<PageDto>.Failure(SiteErrors.PageNotFound);
        }

        // Fix B2-1: images may only point to this tenant's media files.
        if (!await MediaReferences.AreOwnedAsync(
                repository,
                drafts.SelectMany(draft => new[] { draft.PropsJson, draft.StylesJson }),
                cancellationToken))
        {
            return Result<PageDto>.Failure(SiteErrors.InvalidMediaReference);
        }

        if (command.ExpectedUpdatedAt is DateTimeOffset expected &&
            (page.UpdatedAtUtc - expected).Duration() >= VersionTolerance)
        {
            return Result<PageDto>.Failure(SiteErrors.PageVersionConflict);
        }

        // Only the difference on this page changes the website usage: other pages are untouched.
        var objectsDelta = objectsAfter - CanvasContent.CountObjects(page);
        if (await SitePlanLimits.ReserveObjectsAsync(planLimitService, page.WebsiteId, objectsDelta, cancellationToken) is { } limitError)
        {
            return Result<PageDto>.Failure(limitError);
        }

        page.SyncSections(drafts, DateTimeOffset.UtcNow);

        try
        {
            await repository.SaveChangesAsync(cancellationToken);
        }
        catch (SitesConcurrencyException)
        {
            await SitePlanLimits.ReleaseObjectsAsync(planLimitService, page.WebsiteId, objectsDelta, CancellationToken.None);
            return Result<PageDto>.Failure(SiteErrors.PageVersionConflict);
        }
        catch
        {
            await SitePlanLimits.ReleaseObjectsAsync(planLimitService, page.WebsiteId, objectsDelta, CancellationToken.None);
            throw;
        }

        await SitePlanLimits.ReleaseObjectsAsync(planLimitService, page.WebsiteId, -objectsDelta, cancellationToken);
        await SitesCache.InvalidatePageAsync(cache, page.WebsiteId, page.Id, cancellationToken);
        return Result<PageDto>.Success(SiteDtoMapper.ToDto(page));
    }
}

public sealed class GetWebsitePagesHandler(
    ICurrentTenant currentTenant,
    ISitesReadQueries readQueries,
    ICacheService? cache = null) : IQueryHandler<GetWebsitePagesQuery, Result<IReadOnlyList<PageDto>>>
{
    public async Task<Result<IReadOnlyList<PageDto>>> Handle(
        GetWebsitePagesQuery query,
        CancellationToken cancellationToken)
    {
        if (currentTenant.TenantId is not Guid tenantId || tenantId == Guid.Empty)
        {
            return Result<IReadOnlyList<PageDto>>.Failure(SiteErrors.TenantRequired);
        }

        var pages = await SitesCache.GetOrLoadAsync<IReadOnlyList<PageDto>>(
            cache,
            SitesCache.WebsitePagesKey(query.WebsiteId),
            [SitesCache.EditorTag(query.WebsiteId)],
            async ct => await readQueries.GetPagesByWebsiteAsync(tenantId, query.WebsiteId, ct),
            cancellationToken);
        return Result<IReadOnlyList<PageDto>>.Success(pages ?? []);
    }
}

public sealed class GetPageByIdHandler(
    ICurrentTenant currentTenant,
    ISitesReadQueries readQueries,
    ICacheService? cache = null) : IQueryHandler<GetPageByIdQuery, Result<PageDto>>
{
    public async Task<Result<PageDto>> Handle(GetPageByIdQuery query, CancellationToken cancellationToken)
    {
        if (currentTenant.TenantId is not Guid tenantId || tenantId == Guid.Empty)
        {
            return Result<PageDto>.Failure(SiteErrors.TenantRequired);
        }

        var page = await SitesCache.GetOrLoadAsync(
            cache,
            SitesCache.PageKey(query.PageId),
            [SitesCache.PageTag(query.PageId)],
            ct => readQueries.GetPageByIdAsync(tenantId, query.PageId, ct),
            cancellationToken);
        return page is not null
            ? Result<PageDto>.Success(page)
            : Result<PageDto>.Failure(SiteErrors.PageNotFound);
    }
}
