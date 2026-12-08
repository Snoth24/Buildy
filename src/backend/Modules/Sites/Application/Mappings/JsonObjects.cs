using System.Text.Json;

namespace Buildy.Modules.Sites.Application.Mappings;

/// <summary>Converts JSON columns into JSON objects for API responses.</summary>
public static class JsonObjects
{
    private static readonly JsonElement Empty = JsonDocument.Parse("{}").RootElement.Clone();

    /// <returns>The parsed object, or an empty object when the stored value is empty or invalid.</returns>
    public static JsonElement Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return Empty;
        }

        try
        {
            using var document = JsonDocument.Parse(json);
            return document.RootElement.ValueKind == JsonValueKind.Object
                ? document.RootElement.Clone()
                : Empty;
        }
        catch (JsonException)
        {
            return Empty;
        }
    }
}
