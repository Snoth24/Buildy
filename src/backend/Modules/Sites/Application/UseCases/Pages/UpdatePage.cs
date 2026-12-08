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
using Buildy.Modules.Sites.Application.Seo;
using Buildy.Modules.Sites.Domain.Errors;
using Buildy.Modules.Sites.Domain.ValueObjects;

namespace Buildy.Modules.Sites.Application.UseCases.Pages;

/// <summary>
/// Page metadata and SEO (Tarea 12). Null fields are left unchanged. Changes reach the public site
/// on the next publish (snapshot).
/// </summary>
public sealed record UpdatePageCommand(
    Guid PageId,
    string? Title,
    string? Slug,
    string? Description,
    string? SeoTitle,
    string? SeoDescription,
    string? SeoKeywords,
    bool? NoIndex,
    string? OgImageUrl) : ICommand<Result<PageDto>>;

public sealed record GetSeoReportQuery(Guid WebsiteId) : IQuery<Result<SeoReportDto>>;

public sealed class UpdatePageHandler(
    ICurrentTenant currentTenant,
    ISitesRepository repository,
    IAuditLogger auditLogger,
    ICacheService? cache = null) : ICommandHandler<UpdatePageCommand, Result<PageDto>>
{
    public async Task<Result<PageDto>> Handle(UpdatePageCommand command, CancellationToken cancellationToken)
    {
        if (currentTenant.TenantId is null || currentTenant.TenantId == Guid.Empty)
        {
            return Result<PageDto>.Failure(SiteErrors.TenantRequired);
        }

        // Tarea 15B: plain text only (tags, script blocks and script URLs are removed).
        command = command with
        {
            Title = SectionContentSanitizer.SanitizeOptionalText(command.Title),
            Description = SectionContentSanitizer.SanitizeOptionalText(command.Description),
            SeoTitle = SectionContentSanitizer.SanitizeOptionalText(command.SeoTitle),
            SeoDescription = SectionContentSanitizer.SanitizeOptionalText(command.SeoDescription),
            SeoKeywords = SectionContentSanitizer.SanitizeOptionalText(command.SeoKeywords)
        };

        var target = await repository.GetPageWithSectionsAsync(command.PageId, cancellationToken);
        if (target is null)
        {
            return Result<PageDto>.Failure(SiteErrors.PageNotFound);
        }

        var website = await repository.GetWebsiteWithPagesAsync(target.WebsiteId, cancellationToken);
        var page = website?.Pages.FirstOrDefault(p => p.Id == command.PageId);
        if (website is null || page is null)
        {
            return Result<PageDto>.Failure(SiteErrors.PageNotFound);
        }

        if (!await MediaReferences.AreOwnedAsync(repository, [command.OgImageUrl], cancellationToken))
        {
            return Result<PageDto>.Failure(SiteErrors.InvalidMediaReference);
        }

        if (Validate(command) is { } invalid)
        {
            return Result<PageDto>.Failure(invalid);
        }

        var slug = page.Slug;
        if (command.Slug is not null && !page.IsHome)
        {
            slug = SlugHelper.Normalize(command.Slug);
            if (!SlugHelper.IsValidPageSlug(slug))
            {
                return Result<PageDto>.Failure(SiteErrors.Validation(
                    "The page URL must use letters, numbers and hyphens, and cannot be a reserved path (api, media, forms, sitemap, robots...)."));
            }

            if (website.Pages.Any(p => p.Id != page.Id && string.Equals(p.Slug, slug, StringComparison.OrdinalIgnoreCase)))
            {
                return Result<PageDto>.Failure(SiteErrors.PageSlugAlreadyInUse);
            }
        }
        else if (page.IsHome && !string.IsNullOrWhiteSpace(command.Slug))
        {
            return Result<PageDto>.Failure(SiteErrors.Validation("The home page URL is always \"/\"."));
        }

        var now = DateTimeOffset.UtcNow;
        page.UpdateMetadata(command.Title ?? page.Title, page.IsHome ? null : slug, command.Description ?? page.Description, page.Order, now);
        page.UpdateSeo(
            command.SeoTitle ?? page.SeoTitle,
            command.SeoDescription ?? page.SeoDescription,
            command.SeoKeywords ?? page.SeoKeywords,
            command.NoIndex ?? page.NoIndex,
            now);
        if (command.OgImageUrl is not null)
        {
            page.SetOgImage(command.OgImageUrl, now);
        }

        try
        {
            await repository.SaveChangesAsync(cancellationToken);
        }
        catch (SitesConcurrencyException)
        {
            return Result<PageDto>.Failure(SiteErrors.PageVersionConflict);
        }

        await SitesCache.InvalidatePageAsync(cache, website.Id, page.Id, cancellationToken);
        await auditLogger.LogAsync(
            new AuditEntry(
                AuditActions.SiteUpdated,
                "Page",
                page.Id.ToString(),
                new Dictionary<string, string> { ["websiteId"] = website.Id.ToString(), ["change"] = "page.seo" }),
            cancellationToken);

        return Result<PageDto>.Success(SiteDtoMapper.ToDto(page));
    }

    private static Error? Validate(UpdatePageCommand command)
    {
        if (command.Title is not null && (string.IsNullOrWhiteSpace(command.Title) || command.Title.Trim().Length > 150))
        {
            return SiteErrors.Validation("The page title is required and must be at most 150 characters.");
        }

        if (command.Description is not null && command.Description.Trim().Length > 500)
        {
            return SiteErrors.Validation("The page description must be at most 500 characters.");
        }

        if (command.SeoTitle is not null && command.SeoTitle.Trim().Length > SeoRules.MaxTitleLength)
        {
            return SiteErrors.Validation($"The SEO title must be at most {SeoRules.MaxTitleLength} characters.");
        }

        if (command.SeoDescription is not null && command.SeoDescription.Trim().Length > SeoRules.MaxDescriptionLength)
        {
            return SiteErrors.Validation($"The meta description must be at most {SeoRules.MaxDescriptionLength} characters.");
        }

        if (command.SeoKeywords is not null && command.SeoKeywords.Trim().Length > SeoRules.MaxKeywordsLength)
        {
            return SiteErrors.Validation($"Keywords must be at most {SeoRules.MaxKeywordsLength} characters.");
        }

        if (!SeoRules.IsValidOgImageUrl(command.OgImageUrl))
        {
            return SiteErrors.Validation("The social image must be an https URL or a path of the site.");
        }

        return null;
    }
}

/// <summary>SEO warnings for every page of a website (editor panel).</summary>
public sealed class GetSeoReportHandler(
    ICurrentTenant currentTenant,
    ISitesRepository repository,
    ICacheService? cache = null) : IQueryHandler<GetSeoReportQuery, Result<SeoReportDto>>
{
    public async Task<Result<SeoReportDto>> Handle(GetSeoReportQuery query, CancellationToken cancellationToken)
    {
        if (currentTenant.TenantId is null || currentTenant.TenantId == Guid.Empty)
        {
            return Result<SeoReportDto>.Failure(SiteErrors.TenantRequired);
        }

        var report = await SitesCache.GetOrLoadAsync(
            cache,
            SitesCache.SeoReportKey(query.WebsiteId),
            [SitesCache.EditorTag(query.WebsiteId)],
            ct => BuildReportAsync(query.WebsiteId, ct),
            cancellationToken);
        return report is not null
            ? Result<SeoReportDto>.Success(report)
            : Result<SeoReportDto>.Failure(SiteErrors.WebsiteNotFound);
    }

    private async Task<SeoReportDto?> BuildReportAsync(Guid websiteId, CancellationToken ct)
    {
        var website = await repository.GetWebsiteWithPagesAsync(websiteId, ct);
        if (website is null)
        {
            return null;
        }

        var issues = SeoRules.Analyze(website);
        return new SeoReportDto(
            website.Id,
            issues.Count(i => i.Severity == SeoSeverity.Error),
            issues.Count(i => i.Severity == SeoSeverity.Warning),
            issues);
    }
}
