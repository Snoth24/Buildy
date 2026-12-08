using Buildy.BuildingBlocks.Application.Caching;
using Buildy.BuildingBlocks.Application.CQRS;
using Buildy.BuildingBlocks.Domain.MultiTenancy;
using Buildy.BuildingBlocks.Domain.Security;
using Buildy.BuildingBlocks.SharedKernel.Domain;
using Buildy.Modules.Sites.Application.Abstractions;
using Buildy.Modules.Sites.Application.Caching;
using Buildy.Modules.Sites.Application.Content;
using Buildy.Modules.Sites.Application.Contracts;
using Buildy.Modules.Sites.Application.Mappings;
using Buildy.Modules.Sites.Application.Publishing;
using Buildy.Modules.Sites.Domain.Errors;
using Buildy.Modules.Sites.Domain.ValueObjects;

namespace Buildy.Modules.Sites.Application.UseCases.Websites;

public sealed record UpdateWebsiteCommand(
    Guid WebsiteId,
    string? Name,
    string? Slug,
    string? Description,
    string? SeoJson,
    string? SettingsJson,
    string? GlobalStylesJson) : ICommand<Result<WebsiteDto>>;

public sealed class UpdateWebsiteHandler(
    ICurrentTenant currentTenant,
    ISitesRepository repository,
    IAuditLogger auditLogger,
    ICacheService? cache = null) : ICommandHandler<UpdateWebsiteCommand, Result<WebsiteDto>>
{
    public async Task<Result<WebsiteDto>> Handle(UpdateWebsiteCommand command, CancellationToken cancellationToken)
    {
        if (currentTenant.TenantId is null || currentTenant.TenantId == Guid.Empty)
        {
            return Result<WebsiteDto>.Failure(SiteErrors.TenantRequired);
        }

        var website = await repository.GetWebsiteWithPagesAsync(command.WebsiteId, cancellationToken);
        if (website is null)
        {
            return Result<WebsiteDto>.Failure(SiteErrors.WebsiteNotFound);
        }

        if (command.Slug is not null)
        {
            var cleanSlug = SlugHelper.Normalize(command.Slug);
            if (!SlugHelper.IsValidWebsiteSlug(cleanSlug))
            {
                return Result<WebsiteDto>.Failure(SiteErrors.InvalidSlug);
            }

            if (await repository.WebsiteSlugExistsAsync(cleanSlug, website.Id, cancellationToken))
            {
                return Result<WebsiteDto>.Failure(SiteErrors.SlugAlreadyInUse);
            }
        }

        // Tarea 15B: website-level JSON is user content too; same rules as section props and styles.
        string? seoJson = null, settingsJson = null, stylesJson = null;
        if ((!string.IsNullOrWhiteSpace(command.SeoJson) && !SectionContentSanitizer.TrySanitizeProps(command.SeoJson, out seoJson)) ||
            (!string.IsNullOrWhiteSpace(command.SettingsJson) && !SectionContentSanitizer.TrySanitizeProps(command.SettingsJson, out settingsJson)) ||
            (!string.IsNullOrWhiteSpace(command.GlobalStylesJson) && !SectionContentSanitizer.TrySanitizeStyles(command.GlobalStylesJson, out stylesJson)))
        {
            return Result<WebsiteDto>.Failure(SiteErrors.Validation(
                $"SEO, settings and styles must be JSON objects of at most {SectionContentSanitizer.MaxJsonLength / 1024} KB."));
        }

        // Fix B2-1: a social image or logo may only point to this tenant's media files.
        if (!await MediaReferences.AreOwnedAsync(repository, [seoJson, settingsJson, stylesJson], cancellationToken))
        {
            return Result<WebsiteDto>.Failure(SiteErrors.InvalidMediaReference);
        }

        var previousSlug = website.Slug;
        var updateResult = website.UpdateDetails(
            command.Name is null ? null : SectionContentSanitizer.SanitizeText(command.Name),
            command.Slug,
            command.Description is null ? null : SectionContentSanitizer.SanitizeText(command.Description),
            seoJson,
            settingsJson,
            stylesJson);

        if (updateResult.IsFailure)
        {
            return Result<WebsiteDto>.Failure(updateResult.Error!);
        }

        await repository.SaveChangesAsync(cancellationToken);
        await SitesCache.InvalidateWebsiteAsync(cache, website, cancellationToken);
        if (!string.Equals(previousSlug, website.Slug, StringComparison.Ordinal))
        {
            // The free subdomain moved: the old host must stop resolving to this site.
            await PublishedSiteCache.InvalidateWebsiteAsync(cache, website.Id, hosts: true, cancellationToken);
        }

        await auditLogger.LogAsync(
            new AuditEntry(AuditActions.SiteUpdated, "Website", website.Id.ToString(), null),
            cancellationToken);

        return Result<WebsiteDto>.Success(SiteDtoMapper.ToDto(website));
    }
}
