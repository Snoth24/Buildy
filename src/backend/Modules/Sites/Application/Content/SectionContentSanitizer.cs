using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Buildy.Modules.Sites.Application.Content;

/// <summary>
/// Server-side sanitization of user content stored in sections (props and styles JSON).
/// Content is stored as plain data and must be rendered with output encoding; this class makes
/// sure no markup, script URLs or CSS injection vectors are persisted even if a client skips its
/// own validation:
///  - the JSON must be an object, at most <see cref="MaxJsonLength"/> characters and <see cref="MaxDepth"/> levels;
///  - every string loses HTML tags and is truncated to <see cref="MaxStringLength"/>;
///  - strings using javascript:, vbscript: or data: schemes become empty;
///  - in styles, values containing url(...), expression(...) or ';' are dropped.
///  - values of URL keys (names ending in href, url, link, image or src) must pass <see cref="SafeUrls"/>,
///    otherwise they become empty (Tarea 15B).
/// Reused for website-level JSON (SEO, settings, global styles).
/// </summary>
public static partial class SectionContentSanitizer
{
    public const int MaxJsonLength = 64 * 1024;
    public const int MaxDepth = 8;
    public const int MaxStringLength = 5000;

    private static readonly JsonSerializerOptions WriteOptions = new() { WriteIndented = false };

    /// <returns>False when the value is not a JSON object within limits.</returns>
    public static bool TrySanitizeProps(string? json, out string sanitized) =>
        TrySanitize(json, isStyles: false, out sanitized);

    /// <returns>False when the value is not a JSON object within limits.</returns>
    public static bool TrySanitizeStyles(string? json, out string sanitized) =>
        TrySanitize(json, isStyles: true, out sanitized);

    public static string SanitizeText(string value)
    {
        var text = ScriptBlockRegex().Replace(value, string.Empty);
        text = TagRegex().Replace(text, string.Empty).Trim();
        if (text.Length > MaxStringLength)
        {
            text = text[..MaxStringLength];
        }

        return HasDangerousScheme(text) ? string.Empty : text;
    }

    /// <summary><see cref="SanitizeText"/> that keeps null (an omitted field).</summary>
    public static string? SanitizeOptionalText(string? value) => value is null ? null : SanitizeText(value);

    private static bool TrySanitize(string? json, bool isStyles, out string sanitized)
    {
        sanitized = "{}";
        if (string.IsNullOrWhiteSpace(json))
        {
            return true;
        }

        if (json.Length > MaxJsonLength)
        {
            return false;
        }

        JsonNode? node;
        try
        {
            node = JsonNode.Parse(json, documentOptions: new JsonDocumentOptions { MaxDepth = MaxDepth });
        }
        catch (JsonException)
        {
            return false;
        }

        if (node is not JsonObject obj)
        {
            return false;
        }

        SanitizeObject(obj, isStyles);
        sanitized = obj.ToJsonString(WriteOptions);
        return true;
    }

    private static void SanitizeObject(JsonObject obj, bool isStyles)
    {
        foreach (var (key, child) in obj.ToList())
        {
            var clean = SanitizeNode(child, isStyles, key);
            if (clean is null && child is not null)
            {
                obj.Remove(key);
            }
            else if (!ReferenceEquals(clean, child))
            {
                obj[key] = clean;
            }
        }
    }

    private static JsonNode? SanitizeNode(JsonNode? node, bool isStyles, string key)
    {
        switch (node)
        {
            case JsonObject obj:
                SanitizeObject(obj, isStyles);
                return obj;
            case JsonArray array:
                for (var i = array.Count - 1; i >= 0; i--)
                {
                    var item = array[i];
                    var clean = SanitizeNode(item, isStyles, key);
                    if (clean is null && item is not null)
                    {
                        array.RemoveAt(i);
                    }
                    else if (!ReferenceEquals(clean, item))
                    {
                        array[i] = clean;
                    }
                }

                return array;
            case JsonValue value when value.TryGetValue<string>(out var text):
                if (isStyles && UnsafeCssRegex().IsMatch(text))
                {
                    return null;
                }

                var cleanText = SanitizeText(text);
                if (cleanText.Length > 0 && IsUrlKey(key) && SafeUrls.Normalize(cleanText) is null)
                {
                    cleanText = string.Empty;
                }

                return cleanText == text ? value : JsonValue.Create(cleanText);
            default:
                return node;
        }
    }

    private static bool IsUrlKey(string key) =>
        key.EndsWith("href", StringComparison.OrdinalIgnoreCase) ||
        key.EndsWith("url", StringComparison.OrdinalIgnoreCase) ||
        key.EndsWith("link", StringComparison.OrdinalIgnoreCase) ||
        key.EndsWith("image", StringComparison.OrdinalIgnoreCase) ||
        key.EndsWith("src", StringComparison.OrdinalIgnoreCase);

    private static bool HasDangerousScheme(string text)
    {
        // Browsers ignore whitespace/control characters inside the scheme ("java\tscript:").
        Span<char> buffer = stackalloc char[Math.Min(text.Length, 16)];
        var length = 0;
        foreach (var ch in text)
        {
            if (length == buffer.Length)
            {
                break;
            }

            if (!char.IsWhiteSpace(ch) && !char.IsControl(ch))
            {
                buffer[length++] = char.ToLowerInvariant(ch);
            }
        }

        var prefix = buffer[..length];
        return prefix.StartsWith("javascript:") || prefix.StartsWith("vbscript:") || prefix.StartsWith("data:");
    }

    [GeneratedRegex(@"<script\b[^<]*(?:(?!</script>)<[^<]*)*</script>", RegexOptions.IgnoreCase)]
    private static partial Regex ScriptBlockRegex();

    [GeneratedRegex("<[^>]*>")]
    private static partial Regex TagRegex();

    [GeneratedRegex(@"url\s*\(|expression\s*\(|;|@import", RegexOptions.IgnoreCase)]
    private static partial Regex UnsafeCssRegex();
}
