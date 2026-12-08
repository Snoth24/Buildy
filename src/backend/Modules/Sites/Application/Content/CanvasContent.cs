using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Buildy.Modules.Sites.Domain.Constants;
using Buildy.Modules.Sites.Domain.Entities;

namespace Buildy.Modules.Sites.Application.Content;

/// <summary>
/// Props of a <see cref="SectionTypes.Canvas"/> section: a fixed-size artboard with positioned objects
/// (Stencils). Stored as the section props, so it travels through the existing save, version, cache and
/// publish flow.
///
/// <see cref="TryNormalize"/> is the server-side validation: types and ranges are checked, text is
/// sanitized, links pass <see cref="SafeUrls"/>, colors must be hex, and the JSON is rebuilt with the
/// allowed keys only (unknown keys are dropped). Nothing the client sends is rendered as HTML or CSS.
/// </summary>
public static partial class CanvasContent
{
    public const double DefaultWidth = 1200;
    public const double MinWidth = 320;
    public const double MaxWidth = 1920;
    public const double DefaultHeight = 600;
    public const double MinHeight = 100;
    public const double MaxHeight = 6000;
    public const double MinObjectSize = 4;

    /// <summary>Hard cap per canvas, independent of the plan (ObjectsPerWebsite is checked separately).</summary>
    public const int MaxObjectsPerCanvas = 1000;

    /// <summary>A canvas may hold many objects: its own size cap instead of the 64 KB of other sections.</summary>
    public const int MaxJsonLength = 512 * 1024;

    public const int MaxTextLength = 1000;
    public const int MaxOptions = 20;
    public const int MaxOptionLength = 80;

    /// <summary>Tolerance for coordinates rounded by the client.</summary>
    private const double Epsilon = 0.01;

    private static readonly JsonSerializerOptions WriteOptions = new() { WriteIndented = false };

    /// <summary>Validates and normalizes canvas props.</summary>
    /// <param name="objectCount">Number of objects of the normalized canvas.</param>
    /// <param name="error">Why the props were rejected (shown to the client).</param>
    public static bool TryNormalize(string? json, out string normalized, out int objectCount, out string? error)
    {
        normalized = "{}";
        objectCount = 0;
        error = null;

        JsonObject root;
        if (string.IsNullOrWhiteSpace(json))
        {
            root = [];
        }
        else
        {
            if (json.Length > MaxJsonLength)
            {
                error = $"The canvas content exceeds {MaxJsonLength / 1024} KB.";
                return false;
            }

            try
            {
                root = JsonNode.Parse(json, documentOptions: new JsonDocumentOptions { MaxDepth = 8 }) as JsonObject
                    ?? throw new JsonException();
            }
            catch (JsonException)
            {
                error = "The canvas content must be a JSON object.";
                return false;
            }
        }

        if (!TryNumber(root, "width", DefaultWidth, MinWidth, MaxWidth, out var width) ||
            !TryNumber(root, "height", DefaultHeight, MinHeight, MaxHeight, out var height))
        {
            error = $"The canvas must be {MinWidth}-{MaxWidth} px wide and {MinHeight}-{MaxHeight} px high.";
            return false;
        }

        if (!TryColor(root, "background", out var background))
        {
            error = "The canvas background must be a hex color.";
            return false;
        }

        var objects = new JsonArray();
        if (root["objects"] is { } rawObjects)
        {
            if (rawObjects is not JsonArray array)
            {
                error = "Canvas objects must be a list.";
                return false;
            }

            if (array.Count > MaxObjectsPerCanvas)
            {
                error = $"A canvas cannot contain more than {MaxObjectsPerCanvas} objects.";
                return false;
            }

            var ids = new HashSet<Guid>();
            for (var i = 0; i < array.Count; i++)
            {
                if (!TryNormalizeObject(array[i], width, height, i, out var clean, out var id, out error))
                {
                    error = $"Canvas object {i + 1}: {error}";
                    return false;
                }

                if (!ids.Add(id))
                {
                    error = $"Canvas object {i + 1}: duplicated id.";
                    return false;
                }

                objects.Add(clean);
            }
        }

        var result = new JsonObject
        {
            ["width"] = Round(width),
            ["height"] = Round(height)
        };
        if (background is not null)
        {
            result["background"] = background;
        }

        result["objects"] = objects;
        normalized = result.ToJsonString(WriteOptions);
        objectCount = objects.Count;
        return true;
    }

    /// <summary>
    /// Number of objects in stored canvas props. Tolerant: stored props were validated when saved, and
    /// anything unreadable counts as zero.
    /// </summary>
    public static int CountObjects(string? propsJson)
    {
        if (string.IsNullOrWhiteSpace(propsJson))
        {
            return 0;
        }

        try
        {
            using var document = JsonDocument.Parse(propsJson);
            return document.RootElement.ValueKind == JsonValueKind.Object &&
                   document.RootElement.TryGetProperty("objects", out var objects) &&
                   objects.ValueKind == JsonValueKind.Array
                ? objects.GetArrayLength()
                : 0;
        }
        catch (JsonException)
        {
            return 0;
        }
    }

    /// <summary>Canvas objects saved in the page (all its canvas sections, visible or not).</summary>
    public static int CountObjects(Page page) =>
        page.Sections.Where(s => s.Type == SectionTypes.Canvas).Sum(s => CountObjects(s.PropsJson));

    /// <summary>Canvas objects saved in every page of the website: the ObjectsPerWebsite usage.</summary>
    public static int CountObjects(Website website) => website.Pages.Sum(CountObjects);

    /// <summary>Reads stored (already normalized) canvas props for rendering.</summary>
    public static CanvasDocument Read(JsonElement props)
    {
        var width = Number(props, "width") is { } w and >= MinWidth and <= MaxWidth ? w : DefaultWidth;
        var height = Number(props, "height") is { } h and >= MinHeight and <= MaxHeight ? h : DefaultHeight;
        var objects = new List<CanvasObject>();
        if (props.ValueKind == JsonValueKind.Object &&
            props.TryGetProperty("objects", out var items) &&
            items.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in items.EnumerateArray().Take(MaxObjectsPerCanvas))
            {
                var type = String(item, "type");
                if (item.ValueKind != JsonValueKind.Object || !CanvasObjectTypes.IsValid(type))
                {
                    continue;
                }

                objects.Add(new CanvasObject(
                    Guid.TryParse(String(item, "id"), out var id) ? id : Guid.Empty,
                    type!,
                    Number(item, "x") ?? 0,
                    Number(item, "y") ?? 0,
                    Number(item, "width") ?? MinObjectSize,
                    Number(item, "height") ?? MinObjectSize,
                    Number(item, "rotation") ?? 0,
                    (int)(Number(item, "z") ?? 0),
                    String(item, "text"),
                    String(item, "href"),
                    item.TryGetProperty("options", out var options) && options.ValueKind == JsonValueKind.Array
                        ? options.EnumerateArray().Where(o => o.ValueKind == JsonValueKind.String).Select(o => o.GetString()!).ToList()
                        : [],
                    item.TryGetProperty("checked", out var check) && check.ValueKind == JsonValueKind.True,
                    String(item, "fill"),
                    String(item, "stroke"),
                    Number(item, "strokeWidth") ?? 0,
                    Number(item, "opacity") ?? 1,
                    Number(item, "radius") ?? 0,
                    Number(item, "fontSize") ?? 16,
                    String(item, "color")));
            }
        }

        return new CanvasDocument(width, height, String(props, "background"), objects);
    }

    private static bool TryNormalizeObject(
        JsonNode? node,
        double canvasWidth,
        double canvasHeight,
        int index,
        out JsonObject clean,
        out Guid id,
        out string? error)
    {
        clean = [];
        id = Guid.Empty;
        error = null;

        if (node is not JsonObject obj)
        {
            error = "must be an object.";
            return false;
        }

        if (obj["id"] is not JsonValue idValue || !idValue.TryGetValue<string>(out var idText) ||
            !Guid.TryParse(idText, out id) || id == Guid.Empty)
        {
            error = "needs a stable id (GUID).";
            return false;
        }

        var type = obj["type"] is JsonValue typeValue && typeValue.TryGetValue<string>(out var t) ? t : null;
        if (!CanvasObjectTypes.IsValid(type))
        {
            error = "unsupported type.";
            return false;
        }

        if (!TryNumber(obj, "width", null, MinObjectSize, canvasWidth, out var width) ||
            !TryNumber(obj, "height", null, MinObjectSize, canvasHeight, out var height))
        {
            error = $"size must be between {MinObjectSize} px and the canvas size.";
            return false;
        }

        if (!TryNumber(obj, "x", null, 0, canvasWidth - width, out var x) ||
            !TryNumber(obj, "y", null, 0, canvasHeight - height, out var y))
        {
            error = "position must keep the object inside the canvas.";
            return false;
        }

        if (!TryNumber(obj, "rotation", 0, -360, 360, out var rotation) ||
            !TryNumber(obj, "z", index, 0, 100_000, out var z) ||
            !TryNumber(obj, "strokeWidth", 0, 0, 20, out var strokeWidth) ||
            !TryNumber(obj, "opacity", 1, 0, 1, out var opacity) ||
            !TryNumber(obj, "radius", 0, 0, 500, out var radius) ||
            !TryNumber(obj, "fontSize", 16, 8, 120, out var fontSize))
        {
            error = "rotation (-360..360), order, border (0..20), opacity (0..1), corner radius (0..500) or font size (8..120) out of range.";
            return false;
        }

        if (!TryColor(obj, "fill", out var fill) || !TryColor(obj, "stroke", out var stroke) || !TryColor(obj, "color", out var color))
        {
            error = "colors must be hex (#rgb or #rrggbb).";
            return false;
        }

        clean["id"] = id.ToString("D");
        clean["type"] = type;
        clean["x"] = Round(x);
        clean["y"] = Round(y);
        clean["width"] = Round(width);
        clean["height"] = Round(height);
        clean["rotation"] = Round(rotation);
        clean["z"] = (int)Math.Round(z);
        clean["strokeWidth"] = Round(strokeWidth);
        clean["opacity"] = Round(opacity);
        clean["radius"] = Round(radius);
        clean["fontSize"] = Round(fontSize);
        if (fill is not null) clean["fill"] = fill;
        if (stroke is not null) clean["stroke"] = stroke;
        if (color is not null) clean["color"] = color;

        if (CanvasObjectTypes.WithText.Contains(type!) && Text(obj, "text") is { } text)
        {
            var safe = SectionContentSanitizer.SanitizeText(text);
            clean["text"] = safe.Length > MaxTextLength ? safe[..MaxTextLength] : safe;
        }

        if (CanvasObjectTypes.WithHref.Contains(type!) && Text(obj, "href") is { } href && SafeUrls.Normalize(href) is { } safeHref)
        {
            clean["href"] = safeHref;
        }

        if (CanvasObjectTypes.WithOptions.Contains(type!) && obj["options"] is { } rawOptions)
        {
            if (rawOptions is not JsonArray options || options.Count > MaxOptions)
            {
                error = $"options must be a list of up to {MaxOptions} texts.";
                return false;
            }

            var cleanOptions = new JsonArray();
            foreach (var option in options)
            {
                if (option is not JsonValue v || !v.TryGetValue<string>(out var optionText))
                {
                    error = "options must be texts.";
                    return false;
                }

                var safe = SectionContentSanitizer.SanitizeText(optionText);
                cleanOptions.Add(safe.Length > MaxOptionLength ? safe[..MaxOptionLength] : safe);
            }

            clean["options"] = cleanOptions;
        }

        if (CanvasObjectTypes.WithChecked.Contains(type!) && obj["checked"] is JsonValue checkedValue &&
            checkedValue.TryGetValue<bool>(out var isChecked))
        {
            clean["checked"] = isChecked;
        }

        return true;
    }

    /// <param name="fallback">Value when the key is missing; null makes the key required.</param>
    private static bool TryNumber(JsonObject obj, string key, double? fallback, double min, double max, out double value)
    {
        value = fallback ?? 0;
        if (obj[key] is null)
        {
            return fallback is not null;
        }

        if (obj[key] is not JsonValue number || !number.TryGetValue<double>(out var parsed) || !double.IsFinite(parsed))
        {
            return false;
        }

        if (parsed < min - Epsilon || parsed > max + Epsilon)
        {
            return false;
        }

        value = Math.Clamp(parsed, min, Math.Max(min, max));
        return true;
    }

    /// <summary>Missing or empty: no color. Otherwise it must be hex.</summary>
    private static bool TryColor(JsonObject obj, string key, out string? color)
    {
        color = null;
        var text = obj[key] switch
        {
            null => null,
            JsonValue v when v.TryGetValue<string>(out var s) => s,
            _ => "\0"
        };
        if (string.IsNullOrWhiteSpace(text))
        {
            return true;
        }

        if (!HexColor().IsMatch(text.Trim()))
        {
            return false;
        }

        color = text.Trim().ToLowerInvariant();
        return true;
    }

    private static string? Text(JsonObject obj, string key) =>
        obj[key] is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;

    private static double Round(double value) => Math.Round(value, 2, MidpointRounding.AwayFromZero);

    private static double? Number(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object &&
        element.TryGetProperty(name, out var value) &&
        value.ValueKind == JsonValueKind.Number &&
        value.TryGetDouble(out var number) &&
        double.IsFinite(number)
            ? number
            : null;

    private static string? String(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object &&
        element.TryGetProperty(name, out var value) &&
        value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    /// <summary>Formats a number for CSS (invariant culture, at most 4 decimals).</summary>
    public static string Css(double value) => Math.Round(value, 4).ToString("0.####", CultureInfo.InvariantCulture);

    [GeneratedRegex(@"^#(?:[0-9a-fA-F]{3}|[0-9a-fA-F]{6})$")]
    private static partial Regex HexColor();
}

/// <summary>A canvas as stored (see <see cref="CanvasContent.Read"/>).</summary>
public sealed record CanvasDocument(double Width, double Height, string? Background, IReadOnlyList<CanvasObject> Objects);

/// <summary>One positioned object. Coordinates and sizes are px of the canvas design size.</summary>
public sealed record CanvasObject(
    Guid Id,
    string Type,
    double X,
    double Y,
    double Width,
    double Height,
    double Rotation,
    int Z,
    string? Text,
    string? Href,
    IReadOnlyList<string> Options,
    bool Checked,
    string? Fill,
    string? Stroke,
    double StrokeWidth,
    double Opacity,
    double Radius,
    double FontSize,
    string? Color);
