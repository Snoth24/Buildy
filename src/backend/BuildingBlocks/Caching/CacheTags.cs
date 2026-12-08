namespace Buildy.BuildingBlocks.Caching;

public static class CacheTags
{
    private const string GlobalTagPrefix = "global:";

    public static string Global(string tag)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tag);
        return $"{GlobalTagPrefix}{tag}";
    }

    internal static bool IsGlobal(string tag) =>
        tag.StartsWith(GlobalTagPrefix, StringComparison.Ordinal);

    internal static string WithoutGlobalPrefix(string tag) =>
        tag[GlobalTagPrefix.Length..];
}
