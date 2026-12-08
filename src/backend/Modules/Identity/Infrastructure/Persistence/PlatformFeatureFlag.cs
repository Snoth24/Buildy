namespace Buildy.Modules.Identity.Infrastructure.Persistence;

public sealed class PlatformFeatureFlag
{
    public string Name { get; set; } = string.Empty;

    public bool IsEnabled { get; set; }
}

public static class PlatformFeatureFlagNames
{
    public const string RedisCacheEnabled = "RedisCacheEnabled";
}
