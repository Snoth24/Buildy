using System.Text.Json;
using System.Text.RegularExpressions;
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

// Sites keeps its own copy of the proposal shape (alcance §3.10) so it does not depend on the
// AI module: the client sends back the proposal returned by POST /api/ai/site-drafts after the
// user has reviewed and edited it.

/// <summary>A reviewed Laby AI proposal, as approved by the user.</summary>
public sealed record AiProposalInput(
    string? BusinessName,
    string? BusinessType,
    IReadOnlyList<AiPageInput>? Pages,
    AiSeoInput? Seo,
    AiPaletteInput? Palette,
    string? DesignNotes);

public sealed record AiPageInput(
    string? Slug,
    string? Title,
    IReadOnlyList<AiSectionInput>? Sections,
    AiSeoInput? Seo);

public sealed record AiSectionInput(
    string? Type,
    string? Title,
    string? Body,
    IReadOnlyDictionary<string, string>? Props);

public sealed record AiSeoInput(string? Title, string? Description, IReadOnlyList<string>? Keywords);

public sealed record AiPaletteInput(string? Primary, string? Secondary, string? Accent, string? Background, string? Text);

/// <summary>Creates a draft website from a proposal the user explicitly approved. Nothing is published.</summary>
public sealed record CreateWebsiteFromAiProposalCommand(
    string SiteName,
    string Slug,
    AiProposalInput Proposal) : ICommand<Result<WebsiteDto>>;

public sealed partial class CreateWebsiteFromAiProposalHandler(
    ICurrentTenant currentTenant,
    ISitesRepository repository,
    IPlanLimitService planLimitService,
    IAuditLogger auditLogger) : ICommandHandler<CreateWebsiteFromAiProposalCommand, Result<WebsiteDto>>
{
    public const int MaxPages = 20;
    public const int MaxSectionsPerPage = 30;
    private const int MaxTitleLength = 120;
    private const int MaxSeoTitleLength = 70;
    private const int MaxSeoDescriptionLength = 160;
    private const int MaxKeywords = 15;

    public async Task<Result<WebsiteDto>> Handle(CreateWebsiteFromAiProposalCommand command, CancellationToken cancellationToken)
    {
        if (currentTenant.TenantId is not Guid tenantId || tenantId == Guid.Empty)
        {
            return Result<WebsiteDto>.Failure(SiteErrors.TenantRequired);
        }

        var proposal = command.Proposal;
        var pages = proposal?.Pages?.Where(p => p is not null).ToList() ?? [];
        if (pages.Count == 0)
        {
            return Result<WebsiteDto>.Failure(SiteErrors.Validation("The proposal must contain at least one page."));
        }

        if (pages.Count > MaxPages)
        {
            return Result<WebsiteDto>.Failure(SiteErrors.Validation($"A proposal can contain at most {MaxPages} pages."));
        }

        foreach (var page in pages)
        {
            var sections = page.Sections ?? [];
            if (sections.Count > MaxSectionsPerPage)
            {
                return Result<WebsiteDto>.Failure(SiteErrors.TooManySections);
            }

            if (sections.Any(s => s is null || !SectionTypes.IsGenerated(s.Type)))
            {
                return Result<WebsiteDto>.Failure(SiteErrors.InvalidSectionType);
            }
        }

        var siteName = Clip(SectionContentSanitizer.SanitizeText(command.SiteName ?? string.Empty), 150);
        if (siteName.Length == 0)
        {
            return Result<WebsiteDto>.Failure(SiteErrors.Validation("Website name is required."));
        }

        if (await SitePlanLimits.CheckNewWebsiteAsync(planLimitService, cancellationToken) is { } websiteLimit)
        {
            return Result<WebsiteDto>.Failure(websiteLimit);
        }

        var cleanSlug = SlugHelper.Normalize(string.IsNullOrWhiteSpace(command.Slug) ? siteName : command.Slug);
        if (!SlugHelper.IsValidWebsiteSlug(cleanSlug))
        {
            return Result<WebsiteDto>.Failure(SiteErrors.InvalidSlug);
        }

        if (await repository.WebsiteSlugExistsAsync(cleanSlug, null, cancellationToken))
        {
            return Result<WebsiteDto>.Failure(SiteErrors.SlugAlreadyInUse);
        }

        var palette = BuildPalette(proposal!.Palette);
        var createResult = Website.Create(
            tenantId,
            siteName,
            cleanSlug,
            Clip(SectionContentSanitizer.SanitizeText(proposal.BusinessType ?? string.Empty), 500),
            templateId: null,
            globalStylesJson: JsonSerializer.Serialize(palette),
            seoJson: JsonSerializer.Serialize(BuildSiteSeo(proposal.Seo, siteName)),
            settingsJson: JsonSerializer.Serialize(new Dictionary<string, string> { ["createdWith"] = "laby-ai" }));

        if (createResult.IsFailure)
        {
            return Result<WebsiteDto>.Failure(createResult.Error!);
        }

        var website = createResult.Value!;
        if (await SitePlanLimits.CheckPagesAsync(planLimitService, website.Id, pages.Count, cancellationToken) is { } pagesLimit)
        {
            return Result<WebsiteDto>.Failure(pagesLimit);
        }

        var now = DateTimeOffset.UtcNow;
        var usedSlugs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < pages.Count; i++)
        {
            var proposed = pages[i];
            var isHome = i == 0;
            var title = Clip(SectionContentSanitizer.SanitizeText(proposed.Title ?? string.Empty), MaxTitleLength);
            if (title.Length == 0)
            {
                title = isHome ? "Inicio" : $"Página {i + 1}";
            }

            var pageSlug = isHome ? string.Empty : UniquePageSlug(proposed.Slug, title, usedSlugs);
            var pageResult = website.AddPage(title, pageSlug, isHome, now: now);
            if (pageResult.IsFailure)
            {
                return Result<WebsiteDto>.Failure(pageResult.Error!);
            }

            var page = pageResult.Value!;
            var seo = proposed.Seo ?? (isHome ? proposal.Seo : null);
            page.UpdateSeo(
                Clip(SectionContentSanitizer.SanitizeText(seo?.Title ?? title), MaxSeoTitleLength),
                Clip(SectionContentSanitizer.SanitizeText(seo?.Description ?? string.Empty), MaxSeoDescriptionLength),
                JoinKeywords(seo?.Keywords),
                noIndex: false,
                now);

            foreach (var section in proposed.Sections ?? [])
            {
                var type = section.Type!.Trim().ToLowerInvariant();
                var propsJson = JsonSerializer.Serialize(AiSectionPropsMapper.Map(type, section, siteName, palette));
                if (!SectionContentSanitizer.TrySanitizeProps(propsJson, out var safeProps))
                {
                    return Result<WebsiteDto>.Failure(SiteErrors.InvalidSectionContent);
                }

                // Fix B2-1: the proposal comes from the client, so its image URLs are checked too.
                if (!await MediaReferences.AreOwnedAsync(repository, [safeProps], cancellationToken))
                {
                    return Result<WebsiteDto>.Failure(SiteErrors.InvalidMediaReference);
                }

                var name = Clip(SectionContentSanitizer.SanitizeText(section.Title ?? string.Empty), MaxTitleLength);
                page.AddSection(type, name.Length == 0 ? null : name, safeProps, now: now);
            }
        }

        await repository.AddWebsiteAsync(website, cancellationToken);
        await repository.SaveChangesAsync(cancellationToken);
        await SitePlanLimits.RegisterNewWebsiteAsync(planLimitService, website.Id, website.Pages.Count, cancellationToken);

        // The business description and generated copy are not logged, only the outcome.
        await auditLogger.LogAsync(
            new AuditEntry(
                AuditActions.SiteCreated,
                "Website",
                website.Id.ToString(),
                new Dictionary<string, string>
                {
                    ["slug"] = website.Slug,
                    ["source"] = "laby-ai",
                    ["pages"] = website.Pages.Count.ToString(System.Globalization.CultureInfo.InvariantCulture)
                }),
            cancellationToken);

        return Result<WebsiteDto>.Success(SiteDtoMapper.ToDto(website));
    }

    private static Dictionary<string, string> BuildPalette(AiPaletteInput? palette)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        Add("primary", palette?.Primary);
        Add("secondary", palette?.Secondary);
        Add("accent", palette?.Accent);
        Add("background", palette?.Background);
        Add("text", palette?.Text);
        return result;

        void Add(string key, string? value)
        {
            if (value is not null && HexColorRegex().IsMatch(value.Trim()))
            {
                result[key] = value.Trim();
            }
        }
    }

    private static Dictionary<string, object> BuildSiteSeo(AiSeoInput? seo, string siteName) => new()
    {
        ["defaultTitle"] = Clip(SectionContentSanitizer.SanitizeText(seo?.Title ?? siteName), MaxSeoTitleLength),
        ["defaultDescription"] = Clip(SectionContentSanitizer.SanitizeText(seo?.Description ?? string.Empty), MaxSeoDescriptionLength),
        ["keywords"] = CleanKeywords(seo?.Keywords)
    };

    private static string JoinKeywords(IReadOnlyList<string>? keywords) => string.Join(", ", CleanKeywords(keywords));

    private static List<string> CleanKeywords(IReadOnlyList<string>? keywords) =>
        (keywords ?? [])
            .Select(k => Clip(SectionContentSanitizer.SanitizeText(k ?? string.Empty), 50))
            .Where(k => k.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(MaxKeywords)
            .ToList();

    private static string UniquePageSlug(string? proposedSlug, string title, HashSet<string> used)
    {
        var baseSlug = SlugHelper.Normalize(string.IsNullOrWhiteSpace(proposedSlug) ? title : proposedSlug);
        if (baseSlug.Length == 0 || baseSlug is "inicio" or "home" or "index")
        {
            baseSlug = SlugHelper.Normalize(title);
        }

        if (baseSlug.Length == 0)
        {
            baseSlug = "pagina";
        }

        var candidate = baseSlug;
        for (var n = 2; !used.Add(candidate); n++)
        {
            candidate = $"{baseSlug}-{n}";
        }

        return candidate;
    }

    private static string Clip(string value, int max) => value.Length <= max ? value : value[..max].TrimEnd();

    [GeneratedRegex("^#(?:[0-9a-fA-F]{3}|[0-9a-fA-F]{6})$")]
    private static partial Regex HexColorRegex();
}

/// <summary>
/// Maps the generic AI section (title, body, string props) onto the props each section type uses
/// in the builder (frontend features/builder/schema/section-schema.ts). Unknown prop keys are
/// kept so nothing the user edited is lost; everything is sanitized afterwards.
/// </summary>
internal static class AiSectionPropsMapper
{
    public static Dictionary<string, object> Map(
        string type,
        AiSectionInput section,
        string siteName,
        IReadOnlyDictionary<string, string> palette)
    {
        var raw = section.Props ?? new Dictionary<string, string>();
        var props = new Dictionary<string, object>(StringComparer.Ordinal);
        foreach (var (key, value) in raw)
        {
            if (!string.IsNullOrWhiteSpace(key) && key is not ("items" or "href") && value is not null)
            {
                props[key.Trim()] = value;
            }
        }

        var title = section.Title ?? string.Empty;
        var body = section.Body ?? string.Empty;
        raw.TryGetValue("href", out var href);
        var items = SplitItems(raw.TryGetValue("items", out var itemText) ? itemText : null);

        switch (type)
        {
            case SectionTypes.Hero:
                props["headline"] = title;
                props["subheadline"] = body;
                Move(props, "buttonText", "ctaText");
                if (href is not null) props["ctaHref"] = href;
                if (palette.TryGetValue("primary", out var primary)) props.TryAdd("accentColor", primary);
                break;
            case SectionTypes.Services:
                props["title"] = title;
                props["subtitle"] = items.Count > 0 ? string.Empty : body;
                props["items"] = items.Select(i => new Dictionary<string, string> { ["title"] = i, ["description"] = string.Empty }).ToList();
                break;
            case SectionTypes.Form:
                props["title"] = title;
                props["subtitle"] = body;
                break;
            case SectionTypes.Cta:
            case SectionTypes.Whatsapp:
                props["title"] = title;
                props["body"] = body;
                if (href is not null) props["buttonHref"] = href;
                break;
            case SectionTypes.Footer:
                props.TryAdd("brand", string.IsNullOrWhiteSpace(title) ? siteName : title);
                props.TryAdd("copyright", body);
                break;
            case SectionTypes.Gallery:
            case SectionTypes.Testimonials:
                props["title"] = title;
                props["items"] = new List<object>();
                break;
            default:
                // about, text, contact, image
                props["title"] = title;
                if (body.Length > 0) props["body"] = body;
                break;
        }

        return props;
    }

    private static void Move(Dictionary<string, object> props, string from, string to)
    {
        if (props.Remove(from, out var value))
        {
            props[to] = value;
        }
    }

    private static List<string> SplitItems(string? items) =>
        string.IsNullOrWhiteSpace(items)
            ? []
            : items.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Take(12).ToList();
}
