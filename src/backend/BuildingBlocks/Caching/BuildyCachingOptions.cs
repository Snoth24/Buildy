namespace Buildy.BuildingBlocks.Caching;

/// <summary>Configuration section <c>Caching</c>.</summary>
public sealed class BuildyCachingOptions
{
    public const string SectionName = "Caching";

    /// <summary>Prefix for every key and tag, so several environments can share one Redis.</summary>
    public string KeyPrefix { get; set; } = "buildy";

    /// <summary>Total lifetime of an entry when the caller does not pass one.</summary>
    public TimeSpan DefaultExpiration { get; set; } = TimeSpan.FromMinutes(10);

    /// <summary>
    /// Maximum lifetime of the in-memory (L1) copy. Other instances learn about a removal through
    /// Redis (L2), so this bounds how long an instance can keep serving a removed entry.
    /// </summary>
    public TimeSpan LocalExpiration { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>Name of the Redis connection string (Aspire resource "redis"). Without it only L1 is used.</summary>
    public string RedisConnectionName { get; set; } = "redis";
}
