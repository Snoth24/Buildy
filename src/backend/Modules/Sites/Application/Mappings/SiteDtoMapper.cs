using System.Text.Json;
using Buildy.Modules.Sites.Application.Contracts;
using Buildy.Modules.Sites.Domain.Entities;

namespace Buildy.Modules.Sites.Application.Mappings;

internal static class SiteDtoMapper
{
    private static readonly JsonSerializerOptions JsonOpts = new(JsonSerializerDefaults.Web);

    public static WebsiteDto ToDto(Website website) =>
        new(
            website.Id,
            website.TenantId,
            website.Name,
            website.Slug,
            website.Description,
            website.TemplateId,
            website.Status.ToString().ToLowerInvariant(),
            website.PublishedUrl,
            website.CustomDomain,
            website.CustomDomainStatus.ToString().ToLowerInvariant(),
            website.SslStatus.ToString().ToLowerInvariant(),
            website.GlobalStylesJson,
            website.SeoJson,
            website.SettingsJson,
            website.WhatsAppJson,
            website.CreatedAtUtc,
            website.UpdatedAtUtc,
            website.PublishedAtUtc,
            website.Pages
                .OrderBy(p => p.Order)
                .Select(p => new PageSummaryDto(
                    p.Id,
                    p.Title,
                    p.Slug,
                    p.Order,
                    p.IsHome,
                    p.IsPublished,
                    p.Sections.Count,
                    p.UpdatedAtUtc))
                .ToList());

    public static PageDto ToDto(Page page) =>
        new(
            page.Id,
            page.WebsiteId,
            page.Title,
            page.Slug,
            page.Description,
            page.Order,
            page.IsHome,
            page.IsPublished,
            page.SeoTitle,
            page.SeoDescription,
            page.SeoKeywords,
            page.NoIndex,
            page.CreatedAtUtc,
            page.UpdatedAtUtc,
            page.PublishedAtUtc,
            page.Sections
                .OrderBy(s => s.Order)
                .Select(s => new SectionDto(
                    s.Id,
                    s.PageId,
                    s.Type,
                    s.Order,
                    s.Name,
                    JsonObjects.Parse(s.PropsJson),
                    JsonObjects.Parse(s.StylesJson),
                    s.IsVisible,
                    s.CreatedAtUtc,
                    s.UpdatedAtUtc))
                .ToList(),
            page.OgImageUrl);

    public static IReadOnlyList<TemplatePageSeed> ParseTemplatePages(string pagesJson)
    {
        if (string.IsNullOrWhiteSpace(pagesJson))
        {
            return [];
        }

        return JsonSerializer.Deserialize<List<TemplatePageSeed>>(pagesJson, JsonOpts) ?? [];
    }

    internal sealed record TemplatePageSeed(
        string Title,
        string Slug,
        bool IsHome,
        string? Description,
        List<TemplateSectionSeed>? Sections);

    internal sealed record TemplateSectionSeed(
        string Type,
        string? Name,
        string? PropsJson,
        string? StylesJson);
}
