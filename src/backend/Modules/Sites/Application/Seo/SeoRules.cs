using System.Text.Json;
using Buildy.Modules.Sites.Application.Mappings;
using Buildy.Modules.Sites.Application.Publishing;
using Buildy.Modules.Sites.Domain.Constants;
using Buildy.Modules.Sites.Domain.Entities;

namespace Buildy.Modules.Sites.Application.Seo;

/// <summary>
/// SEO rules of Tarea 12. Hard limits are enforced when saving a page; the recommendations are
/// returned as warnings for the editor (the portal mirrors them in core/utils/seo-warnings.ts).
/// </summary>
public static class SeoRules
{
    // Hard limits (validation errors).
    public const int MaxTitleLength = 120;
    public const int MaxDescriptionLength = 320;
    public const int MaxKeywordsLength = 500;

    // Recommendations (warnings): what search engines usually show.
    public const int RecommendedTitleMax = 60;
    public const int RecommendedTitleMin = 10;
    public const int RecommendedDescriptionMin = 50;
    public const int RecommendedDescriptionMax = 160;

    /// <summary>Open Graph images: https URLs or paths of the site itself.</summary>
    public static bool IsValidOgImageUrl(string? url) =>
        string.IsNullOrWhiteSpace(url) ||
        (url.Trim().Length <= 500 &&
         PublishedSiteRenderer.SafeUrl(url.Trim()) is { } safe &&
         (safe.StartsWith("https://", StringComparison.Ordinal) || (safe.StartsWith('/') && !safe.StartsWith("//", StringComparison.Ordinal))));

    public static IReadOnlyList<SeoIssueDto> Analyze(Website website)
    {
        var pages = website.Pages.OrderByDescending(p => p.IsHome).ThenBy(p => p.Order).ToList();
        var issues = new List<SeoIssueDto>();

        var duplicateSlugs = pages
            .GroupBy(p => p.Slug, StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Count() > 1)
            .Select(g => g.Key)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var duplicateTitles = pages
            .Select(p => (Page: p, Title: EffectiveTitle(p)))
            .Where(x => x.Title.Length > 0)
            .GroupBy(x => x.Title, StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Count() > 1)
            .Select(g => g.Key)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var page in pages)
        {
            void Add(string code, string severity, string field, string message, Guid? sectionId = null) =>
                issues.Add(new SeoIssueDto(page.Id, code, severity, field, message, sectionId));

            var title = (page.SeoTitle ?? string.Empty).Trim();
            if (title.Length == 0)
            {
                Add("title.missing", SeoSeverity.Warning, "seoTitle", "Falta el título SEO; se usará el título de la página.");
            }
            else if (title.Length > RecommendedTitleMax)
            {
                Add("title.tooLong", SeoSeverity.Warning, "seoTitle", $"El título SEO tiene {title.Length} caracteres; los buscadores muestran unos {RecommendedTitleMax}.");
            }
            else if (title.Length < RecommendedTitleMin)
            {
                Add("title.tooShort", SeoSeverity.Info, "seoTitle", "El título SEO es muy corto; describe mejor la página.");
            }

            if (duplicateTitles.Contains(EffectiveTitle(page)))
            {
                Add("title.duplicate", SeoSeverity.Warning, "seoTitle", "Otra página tiene el mismo título SEO.");
            }

            var description = (page.SeoDescription ?? string.Empty).Trim();
            if (description.Length == 0)
            {
                Add("description.missing", SeoSeverity.Warning, "seoDescription", "Falta la meta descripción.");
            }
            else if (description.Length > RecommendedDescriptionMax)
            {
                Add("description.tooLong", SeoSeverity.Warning, "seoDescription", $"La meta descripción tiene {description.Length} caracteres; se recomienda un máximo de {RecommendedDescriptionMax}.");
            }
            else if (description.Length < RecommendedDescriptionMin)
            {
                Add("description.tooShort", SeoSeverity.Info, "seoDescription", $"La meta descripción es corta; se recomiendan al menos {RecommendedDescriptionMin} caracteres.");
            }

            if (duplicateSlugs.Contains(page.Slug))
            {
                Add("slug.duplicate", SeoSeverity.Error, "slug", "Otra página usa la misma URL.");
            }

            if (page.IsHome && page.NoIndex)
            {
                Add("home.noIndex", SeoSeverity.Warning, "noIndex", "La página de inicio está marcada como no indexable: el sitio no aparecerá en buscadores.");
            }

            foreach (var section in page.Sections.Where(s => s.IsVisible).OrderBy(s => s.Order))
            {
                foreach (var message in MissingAltTexts(section))
                {
                    Add("image.altMissing", SeoSeverity.Warning, "alt", message, section.Id);
                }
            }
        }

        return issues;
    }

    private static string EffectiveTitle(Page page) =>
        (string.IsNullOrWhiteSpace(page.SeoTitle) ? page.Title : page.SeoTitle).Trim();

    private static IEnumerable<string> MissingAltTexts(Section section)
    {
        var props = JsonObjects.Parse(section.PropsJson);
        if (props.ValueKind != JsonValueKind.Object)
        {
            yield break;
        }

        if (section.Type == SectionTypes.Image && HasText(props, "imageUrl") && !HasText(props, "alt"))
        {
            yield return "La imagen no tiene texto alternativo.";
        }

        if (section.Type == SectionTypes.Gallery &&
            props.TryGetProperty("items", out var items) &&
            items.ValueKind == JsonValueKind.Array)
        {
            var index = 0;
            foreach (var item in items.EnumerateArray())
            {
                index++;
                // The gallery uses the caption as alternative text when there is no explicit alt.
                if (item.ValueKind == JsonValueKind.Object && HasText(item, "imageUrl") &&
                    !HasText(item, "alt") && !HasText(item, "caption"))
                {
                    yield return $"La imagen {index} de la galería no tiene texto alternativo (leyenda).";
                }
            }
        }
    }

    private static bool HasText(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) &&
        value.ValueKind == JsonValueKind.String &&
        !string.IsNullOrWhiteSpace(value.GetString());
}

public static class SeoSeverity
{
    public const string Error = "error";
    public const string Warning = "warning";
    public const string Info = "info";
}

public sealed record SeoIssueDto(Guid PageId, string Code, string Severity, string Field, string Message, Guid? SectionId);

public sealed record SeoReportDto(
    Guid WebsiteId,
    int ErrorCount,
    int WarningCount,
    IReadOnlyList<SeoIssueDto> Issues);
