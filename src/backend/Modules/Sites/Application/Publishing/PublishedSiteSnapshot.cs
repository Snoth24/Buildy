using System.Text.Json;
using Buildy.Modules.Sites.Application.Mappings;
using Buildy.Modules.Sites.Domain.Entities;

namespace Buildy.Modules.Sites.Application.Publishing;

/// <summary>
/// The content a published site serves, frozen at publish time (Website.PublishedSnapshotJson).
/// Only visible sections are included; props and styles were sanitized when saved.
/// </summary>
public sealed record PublishedSiteSnapshot(
    int Version,
    Guid WebsiteId,
    string Name,
    string? Description,
    JsonElement GlobalStyles,
    JsonElement Seo,
    JsonElement WhatsApp,
    IReadOnlyList<PublishedPage> Pages,
    DateTimeOffset PublishedAtUtc)
{
    public const int CurrentVersion = 1;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static PublishedSiteSnapshot From(Website website, DateTimeOffset publishedAt) => new(
        CurrentVersion,
        website.Id,
        website.Name,
        website.Description,
        JsonObjects.Parse(website.GlobalStylesJson),
        JsonObjects.Parse(website.SeoJson),
        JsonObjects.Parse(website.WhatsAppJson),
        website.Pages
            .OrderByDescending(p => p.IsHome)
            .ThenBy(p => p.Order)
            .Select(page => new PublishedPage(
                page.Id,
                page.Slug,
                page.Title,
                page.IsHome,
                new PublishedPageSeo(
                    NullIfEmpty(page.SeoTitle),
                    NullIfEmpty(page.SeoDescription),
                    NullIfEmpty(page.SeoKeywords),
                    page.NoIndex,
                    NullIfEmpty(page.OgImageUrl)),
                page.Sections
                    .Where(s => s.IsVisible)
                    .OrderBy(s => s.Order)
                    .Select(s => new PublishedSection(s.Id, s.Type, JsonObjects.Parse(s.PropsJson), JsonObjects.Parse(s.StylesJson)))
                    .ToList()))
            .ToList(),
        publishedAt);

    public string ToJson() => JsonSerializer.Serialize(this, Json);

    public static PublishedSiteSnapshot? FromJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<PublishedSiteSnapshot>(json, Json);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>The page for a request path: "/" is the home page, "/servicios" the page with that slug.</summary>
    public PublishedPage? FindPage(string? path)
    {
        var slug = (path ?? string.Empty).Trim().Trim('/').ToLowerInvariant();
        return slug.Length == 0
            ? Pages.FirstOrDefault(p => p.IsHome) ?? Pages.FirstOrDefault()
            : Pages.FirstOrDefault(p => !p.IsHome && string.Equals(p.Slug, slug, StringComparison.OrdinalIgnoreCase));
    }

    private static string? NullIfEmpty(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;
}

public sealed record PublishedPage(
    Guid Id,
    string Slug,
    string Title,
    bool IsHome,
    PublishedPageSeo Seo,
    IReadOnlyList<PublishedSection> Sections);

public sealed record PublishedPageSeo(string? Title, string? Description, string? Keywords, bool NoIndex, string? OgImage = null);

public sealed record PublishedSection(Guid Id, string Type, JsonElement Props, JsonElement Styles);
