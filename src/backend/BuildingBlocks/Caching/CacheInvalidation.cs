using System.Text.Json;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using StackExchange.Redis;

namespace Buildy.BuildingBlocks.Caching;

/// <summary>A removal made on one API instance, to be applied to the L1 of the others.</summary>
public sealed record CacheInvalidationMessage(string Origin, bool IsTag, string Value);

/// <summary>
/// Spreads cache removals between API instances. HybridCache has no backplane: without it, the
/// other instances keep their in-memory (L1) copy until <see cref="BuildyCachingOptions.LocalExpiration"/>.
/// </summary>
public interface ICacheInvalidationBus
{
    /// <summary>Identifies this instance, so it ignores its own messages.</summary>
    string NodeId { get; }

    bool IsRedisBacked => false;

    Task PublishAsync(bool isTag, string value, CancellationToken ct);

    Task SubscribeAsync(Func<CacheInvalidationMessage, Task> handler, CancellationToken ct);

    Task UnsubscribeAsync(CancellationToken ct) => Task.CompletedTask;
}

/// <summary>Single instance (no Redis): nothing to spread.</summary>
public sealed class NullCacheInvalidationBus : ICacheInvalidationBus
{
    public string NodeId { get; } = Guid.NewGuid().ToString("N");

    public Task PublishAsync(bool isTag, string value, CancellationToken ct) => Task.CompletedTask;

    public Task SubscribeAsync(Func<CacheInvalidationMessage, Task> handler, CancellationToken ct) => Task.CompletedTask;
}

/// <summary>Redis pub/sub on the channel <c>{KeyPrefix}:cache-invalidation</c>.</summary>
public sealed class RedisCacheInvalidationBus(
    string connectionString,
    IOptions<BuildyCachingOptions> options,
    ILogger<RedisCacheInvalidationBus> logger,
    IRedisCacheFeatureFlag featureFlag) : ICacheInvalidationBus, IAsyncDisposable
{
    private readonly SemaphoreSlim _connectLock = new(1, 1);
    private readonly RedisChannel _channel = RedisChannel.Literal($"{options.Value.KeyPrefix}:cache-invalidation");
    private ConnectionMultiplexer? _connection;

    public string NodeId { get; } = Guid.NewGuid().ToString("N");
    public bool IsRedisBacked => true;

    public async Task PublishAsync(bool isTag, string value, CancellationToken ct)
    {
        if (!featureFlag.IsEnabled)
        {
            return;
        }

        try
        {
            var subscriber = (await ConnectAsync(ct)).GetSubscriber();
            var payload = JsonSerializer.Serialize(new CacheInvalidationMessage(NodeId, isTag, value));
            await subscriber.PublishAsync(_channel, payload);
        }
        catch (Exception ex) when (ex is RedisException or TimeoutException)
        {
            // The removal already happened in L1 and L2; other instances converge within LocalExpiration.
            logger.LogWarning(ex, "Could not publish a cache invalidation; other instances will refresh on local expiration.");
        }
    }

    public async Task SubscribeAsync(Func<CacheInvalidationMessage, Task> handler, CancellationToken ct)
    {
        if (!featureFlag.IsEnabled)
        {
            return;
        }

        var subscriber = (await ConnectAsync(ct)).GetSubscriber();
        await subscriber.SubscribeAsync(_channel, (channelName, payload) =>
        {
            CacheInvalidationMessage? message;
            try
            {
                message = JsonSerializer.Deserialize<CacheInvalidationMessage>(payload.ToString());
            }
            catch (JsonException)
            {
                return;
            }

            if (message is not null && message.Origin != NodeId && !string.IsNullOrWhiteSpace(message.Value))
            {
                _ = handler(message);
            }
        });
    }

    public async Task UnsubscribeAsync(CancellationToken ct)
    {
        await _connectLock.WaitAsync(ct);
        try
        {
            if (_connection is null)
            {
                return;
            }

            var connection = _connection;
            await connection.GetSubscriber().UnsubscribeAsync(_channel);
            _connection = null;
            await connection.DisposeAsync();
        }
        finally
        {
            _connectLock.Release();
        }
    }

    private async Task<ConnectionMultiplexer> ConnectAsync(CancellationToken ct)
    {
        if (_connection is not null)
        {
            return _connection;
        }

        await _connectLock.WaitAsync(ct);
        try
        {
            if (_connection is null)
            {
                var configuration = ConfigurationOptions.Parse(connectionString);
                configuration.AbortOnConnectFail = false;
                _connection = await ConnectionMultiplexer.ConnectAsync(configuration);
            }

            return _connection;
        }
        finally
        {
            _connectLock.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_connection is not null)
        {
            await _connection.DisposeAsync();
        }

        _connectLock.Dispose();
    }
}

/// <summary>Applies removals published by other instances to this instance's HybridCache.</summary>
public sealed class CacheInvalidationListener(
    HybridCache cache,
    ICacheInvalidationBus bus,
    IRedisCacheFeatureFlag featureFlag,
    ILogger<CacheInvalidationListener> logger) : BackgroundService
{
    private static readonly TimeSpan RefreshInterval = TimeSpan.FromSeconds(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var subscribed = false;
        using var timer = new PeriodicTimer(RefreshInterval);
        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                var shouldSubscribe = !bus.IsRedisBacked || featureFlag.IsEnabled;
                if (shouldSubscribe && !subscribed)
                {
                    try
                    {
                        await bus.SubscribeAsync(ApplyAsync, stoppingToken);
                        subscribed = true;
                    }
                    catch (Exception ex) when (ex is RedisException or TimeoutException)
                    {
                        logger.LogWarning(ex, "Cache invalidation channel unavailable; retrying.");
                    }
                }
                else if (!shouldSubscribe && subscribed)
                {
                    try
                    {
                        await bus.UnsubscribeAsync(stoppingToken);
                        subscribed = false;
                    }
                    catch (Exception ex) when (ex is RedisException or TimeoutException)
                    {
                        logger.LogWarning(ex, "Could not stop the Redis cache invalidation listener.");
                    }
                }

                await timer.WaitForNextTickAsync(stoppingToken);
            }
        }
        finally
        {
            if (subscribed)
            {
                await bus.UnsubscribeAsync(CancellationToken.None);
            }
        }
    }

    /// <summary>Visible for tests.</summary>
    public async Task ApplyAsync(CacheInvalidationMessage message)
    {
        try
        {
            if (message.IsTag)
            {
                await cache.RemoveByTagAsync(message.Value);
            }
            else
            {
                await cache.RemoveAsync(message.Value);
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Could not apply a remote cache invalidation.");
        }
    }
}
