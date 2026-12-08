using System.Text.Json;
using Buildy.BuildingBlocks.Application.Contracts;
using Buildy.BuildingBlocks.Application.CQRS;
using Buildy.BuildingBlocks.Domain.MultiTenancy;
using Buildy.BuildingBlocks.Domain.Security;
using Buildy.BuildingBlocks.SharedKernel.Domain;
using Buildy.Modules.Sites.Application.Abstractions;
using Buildy.Modules.Sites.Application.Content;
using Buildy.Modules.Sites.Application.Contracts;
using Buildy.Modules.Sites.Application.Mappings;
using Buildy.Modules.Sites.Domain.Constants;
using Buildy.Modules.Sites.Domain.Entities;
using Buildy.Modules.Sites.Domain.Errors;
using Buildy.Modules.Sites.Domain.ValueObjects;

namespace Buildy.Modules.Sites.Application.UseCases.Websites;

public sealed record CreateWebsiteCommand(
    string Name,
    string Slug,
    string? Description,
    Guid? TemplateId) : ICommand<Result<WebsiteDto>>;

public sealed class CreateWebsiteHandler(
    ICurrentTenant currentTenant,
    ISitesRepository repository,
    IPlanLimitService planLimitService,
    IAuditLogger auditLogger) : ICommandHandler<CreateWebsiteCommand, Result<WebsiteDto>>
{
    public async Task<Result<WebsiteDto>> Handle(CreateWebsiteCommand command, CancellationToken cancellationToken)
    {
        if (currentTenant.TenantId is not Guid tenantId || tenantId == Guid.Empty)
        {
            return Result<WebsiteDto>.Failure(SiteErrors.TenantRequired);
        }

        if (await SitePlanLimits.CheckNewWebsiteAsync(planLimitService, cancellationToken) is { } websiteLimit)
        {
            return Result<WebsiteDto>.Failure(websiteLimit);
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

        Template? template = null;
        if (command.TemplateId is Guid templateId)
        {
            template = await repository.GetTemplateAsync(templateId, cancellationToken);
            if (template is null)
            {
                return Result<WebsiteDto>.Failure(SiteErrors.TemplateNotFound);
            }
        }

        var createResult = Website.Create(
            tenantId,
            SectionContentSanitizer.SanitizeText(command.Name),
            cleanSlug,
            SectionContentSanitizer.SanitizeOptionalText(command.Description),
            template?.Id,
            template?.GlobalStylesJson,
            template?.SeoDefaultsJson);

        if (createResult.IsFailure)
        {
            return Result<WebsiteDto>.Failure(createResult.Error!);
        }

        var website = createResult.Value!;

        if (template is not null)
        {
            var templatePages = SiteDtoMapper.ParseTemplatePages(template.PagesJson);
            if (await SitePlanLimits.CheckPagesAsync(planLimitService, website.Id, templatePages.Count, cancellationToken) is { } pagesLimit)
            {
                return Result<WebsiteDto>.Failure(pagesLimit);
            }

            foreach (var tp in templatePages)
            {
                var pageResult = website.AddPage(tp.Title, tp.Slug, tp.IsHome, tp.Description);
                if (pageResult.IsFailure)
                {
                    return Result<WebsiteDto>.Failure(pageResult.Error!);
                }

                var page = pageResult.Value!;
                if (tp.Sections is not null)
                {
                    foreach (var ts in tp.Sections.Where(s => SectionTypes.IsGenerated(s.Type)))
                    {
                        page.AddSection(ts.Type, ts.Name, ts.PropsJson, ts.StylesJson);
                    }
                }
            }
        }
        else
        {
            if (await SitePlanLimits.CheckPagesAsync(planLimitService, website.Id, 1, cancellationToken) is { } pagesLimit)
            {
                return Result<WebsiteDto>.Failure(pagesLimit);
            }

            var homeResult = website.AddPage("Inicio", string.Empty, isHome: true, SectionContentSanitizer.SanitizeOptionalText(command.Description));
            if (homeResult.IsSuccess)
            {
                var heroProps = JsonSerializer.Serialize(new Dictionary<string, string>
                {
                    ["headline"] = SectionContentSanitizer.SanitizeText(website.Name),
                    ["subheadline"] = "Bienvenido a nuestro sitio web",
                    ["ctaText"] = "Contáctanos",
                    ["ctaHref"] = "#contacto"
                });
                homeResult.Value!.AddSection(SectionTypes.Hero, "Portada", heroProps);
            }
        }

        await repository.AddWebsiteAsync(website, cancellationToken);
        await repository.SaveChangesAsync(cancellationToken);
        await SitePlanLimits.RegisterNewWebsiteAsync(planLimitService, website.Id, website.Pages.Count, cancellationToken);

        await auditLogger.LogAsync(
            new AuditEntry(
                AuditActions.SiteCreated,
                "Website",
                website.Id.ToString(),
                new Dictionary<string, string>
                {
                    ["slug"] = website.Slug,
                    ["fromTemplate"] = (template is not null).ToString()
                }),
            cancellationToken);

        return Result<WebsiteDto>.Success(SiteDtoMapper.ToDto(website));
    }
}
