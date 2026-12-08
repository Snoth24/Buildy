using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Buildy.Modules.Sites.Domain.ValueObjects;

/// <summary>
/// Normalizes and validates URL-safe slugs for websites and pages.
/// </summary>
public static partial class SlugHelper
{
    public static string Normalize(string? input, bool allowEmpty = false)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return allowEmpty ? string.Empty : string.Empty;
        }

        var normalized = input.Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(normalized.Length);
        foreach (var ch in normalized)
        {
            var category = CharUnicodeInfo.GetUnicodeCategory(ch);
            if (category != UnicodeCategory.NonSpacingMark)
            {
                sb.Append(ch);
            }
        }

        var ascii = sb.ToString().Normalize(NormalizationForm.FormC);
        var slug = NonAlphanumericRegex().Replace(ascii, "-").Trim('-');
        return slug.Length > 63 ? slug[..63].Trim('-') : slug;
    }

    /// <summary>
    /// Subdomains of the platform that customers must never obtain as their free subdomain.
    /// </summary>
    public static readonly IReadOnlySet<string> ReservedWebsiteSlugs = new HashSet<string>(StringComparer.Ordinal)
    {
        "www", "api", "app", "admin", "portal", "dashboard", "auth", "login", "mail", "smtp",
        "static", "cdn", "assets", "media", "blob", "blobs", "status", "docs", "help", "support",
        "billing", "buildy", "laby", "dev", "test", "staging"
    };

    /// <summary>
    /// Page paths the public site host already uses (API, health checks, OpenAPI, media, forms):
    /// a page with one of these slugs would never be reachable.
    /// </summary>
    public static readonly IReadOnlySet<string> ReservedPageSlugs = new HashSet<string>(StringComparer.Ordinal)
    {
        "api", "health", "alive", "openapi", "media", "forms", "sitemap", "robots", "favicon"
    };

    public static bool IsValidPageSlug(string? slug) =>
        !string.IsNullOrWhiteSpace(slug) &&
        slug.Length <= 63 &&
        ValidSlugRegex().IsMatch(slug) &&
        !ReservedPageSlugs.Contains(slug);

    public static bool IsValidWebsiteSlug(string? slug) =>
        !string.IsNullOrWhiteSpace(slug) &&
        slug.Length is >= 3 and <= 63 &&
        ValidSlugRegex().IsMatch(slug) &&
        !ReservedWebsiteSlugs.Contains(slug);

    [GeneratedRegex("[^a-z0-9]+")]
    private static partial Regex NonAlphanumericRegex();

    [GeneratedRegex("^[a-z0-9]+(?:-[a-z0-9]+)*$")]
    private static partial Regex ValidSlugRegex();
}
