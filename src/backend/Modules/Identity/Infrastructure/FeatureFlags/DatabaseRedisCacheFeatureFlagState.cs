using Buildy.BuildingBlocks.Caching;

namespace Buildy.Modules.Identity.Infrastructure.FeatureFlags;

internal sealed class DatabaseRedisCacheFeatureFlagState : IRedisCacheFeatureFlag
{
    private int _isEnabled;

    public bool IsEnabled => Volatile.Read(ref _isEnabled) == 1;

    public bool SetEnabled(bool enabled) =>
        Interlocked.Exchange(ref _isEnabled, enabled ? 1 : 0) != (enabled ? 1 : 0);
}
