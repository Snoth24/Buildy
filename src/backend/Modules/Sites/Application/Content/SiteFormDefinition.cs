using System.Text.Json;
using System.Text.RegularExpressions;

namespace Buildy.Modules.Sites.Application.Content;

public sealed record SiteFormField(string Name, string Label, string Type, bool IsRequired);

public static partial class SiteFormDefinition
{
    private static readonly IReadOnlyList<SiteFormField> DefaultFields =
    [
        new("name", "Nombre", "text", true),
        new("email", "Correo", "email", true),
        new("phone", "Teléfono", "phone", false),
        new("message", "Mensaje", "textarea", false)
    ];
    private static readonly HashSet<string> ReservedNames = new(StringComparer.Ordinal)
    {
        "websiteId",
        "pageId",
        "formId"
    };

    public static bool TryParse(JsonElement props, out IReadOnlyList<SiteFormField> fields)
    {
        fields = DefaultFields;
        if (props.ValueKind != JsonValueKind.Object || !props.TryGetProperty("fields", out var value))
        {
            return true;
        }

        if (value.ValueKind != JsonValueKind.Array || value.GetArrayLength() is 0 or > 20)
        {
            return false;
        }

        var parsed = new List<SiteFormField>();
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in value.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object)
            {
                return false;
            }

            var name = GetString(item, "name") ?? GetString(item, "key");
            var label = GetString(item, "label");
            var type = GetString(item, "type")?.ToLowerInvariant();
            var required = GetBoolean(item, "required") ?? GetBoolean(item, "isRequired") ?? false;
            if (name is null || !FieldNameRegex().IsMatch(name) || ReservedNames.Contains(name) ||
                label is null || label.Length is 0 or > 100 ||
                type is not ("text" or "email" or "phone" or "textarea") ||
                !names.Add(name))
            {
                return false;
            }

            parsed.Add(new SiteFormField(name, label, type, required));
        }

        fields = parsed;
        return true;
    }

    private static string? GetString(JsonElement element, string propertyName) =>
        element.TryGetProperty(propertyName, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()?.Trim()
            : null;

    private static bool? GetBoolean(JsonElement element, string propertyName) =>
        element.TryGetProperty(propertyName, out var value) && value.ValueKind is JsonValueKind.True or JsonValueKind.False
            ? value.GetBoolean()
            : null;

    [GeneratedRegex("^[a-z][a-z0-9_]{0,39}$", RegexOptions.CultureInvariant)]
    private static partial Regex FieldNameRegex();
}
