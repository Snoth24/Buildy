namespace Buildy.BuildingBlocks.Caching;

public interface IRedisCacheFeatureFlag
{
    bool IsEnabled { get; }
}
