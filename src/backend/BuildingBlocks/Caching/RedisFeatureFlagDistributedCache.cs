using Microsoft.Extensions.Caching.Distributed;

namespace Buildy.BuildingBlocks.Caching;

internal sealed class RedisFeatureFlagDistributedCache(
    IDistributedCache redisCache,
    IRedisCacheFeatureFlag featureFlag) : IDistributedCache, IDisposable, IAsyncDisposable
{
    public byte[]? Get(string key) =>
        featureFlag.IsEnabled ? redisCache.Get(key) : null;

    public Task<byte[]?> GetAsync(string key, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        return featureFlag.IsEnabled
            ? redisCache.GetAsync(key, token)
            : Task.FromResult<byte[]?>(null);
    }

    public void Set(string key, byte[] value, DistributedCacheEntryOptions options)
    {
        if (featureFlag.IsEnabled)
        {
            redisCache.Set(key, value, options);
        }
    }

    public Task SetAsync(
        string key,
        byte[] value,
        DistributedCacheEntryOptions options,
        CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        return featureFlag.IsEnabled
            ? redisCache.SetAsync(key, value, options, token)
            : Task.CompletedTask;
    }

    public void Refresh(string key)
    {
        if (featureFlag.IsEnabled)
        {
            redisCache.Refresh(key);
        }
    }

    public Task RefreshAsync(string key, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        return featureFlag.IsEnabled
            ? redisCache.RefreshAsync(key, token)
            : Task.CompletedTask;
    }

    public void Remove(string key)
    {
        if (featureFlag.IsEnabled)
        {
            redisCache.Remove(key);
        }
    }

    public Task RemoveAsync(string key, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        return featureFlag.IsEnabled
            ? redisCache.RemoveAsync(key, token)
            : Task.CompletedTask;
    }

    public void Dispose()
    {
        if (redisCache is IDisposable disposable)
        {
            disposable.Dispose();
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (redisCache is IAsyncDisposable asyncDisposable)
        {
            await asyncDisposable.DisposeAsync();
        }
        else if (redisCache is IDisposable disposable)
        {
            disposable.Dispose();
        }
    }
}
