namespace Buildy.BuildingBlocks.Application.Caching;

public sealed record CacheOptions
{
    public TimeSpan? Expiration { get; init; }

    public CacheScope Scope { get; init; } = CacheScope.Tenant;
}
