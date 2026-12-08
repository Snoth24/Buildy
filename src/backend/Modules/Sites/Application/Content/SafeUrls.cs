using System.Text.RegularExpressions;

namespace Buildy.Modules.Sites.Application.Content;

/// <summary>
/// URL policy for user content (Tarea 15B), shared by the server-side sanitizer and the published
/// renderer: http(s), mailto and tel URLs, in-page anchors, site paths and site-relative paths only.
/// Protocol-relative ("//host"), backslash and any other scheme (javascript:, data:, vbscript:,
/// file:...) are rejected. Control characters and whitespace are removed first, as browsers do.
/// </summary>
public static partial class SafeUrls
{
    public const int MaxLength = 2048;

    /// <returns>The URL to emit (site-relative paths gain a leading "/"), or null when not allowed.</returns>
    public static string? Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var url = ControlChars().Replace(value.Trim(), string.Empty);
        if (url.Length == 0 || url.Length > MaxLength || url.Contains('\\'))
        {
            return null;
        }

        if (url.StartsWith('#') || (url.StartsWith('/') && !url.StartsWith("//", StringComparison.Ordinal)))
        {
            return url;
        }

        if (Uri.TryCreate(url, UriKind.Absolute, out var uri))
        {
            return uri.Scheme is "http" or "https" or "mailto" or "tel" ? uri.AbsoluteUri : null;
        }

        // "contacto" or "servicios#precios": relative to the site.
        return url.Contains(':') ? null : "/" + url;
    }

    /// <summary>Images: https or a path of the site.</summary>
    public static string? NormalizeImage(string? value) =>
        Normalize(value) is { } url && (url.StartsWith("https://", StringComparison.Ordinal) || url.StartsWith('/')) ? url : null;

    [GeneratedRegex(@"[\u0000-\u001F\u007F\s]+")]
    private static partial Regex ControlChars();
}
