using System.Diagnostics;
using Buildy.BuildingBlocks.Application.Caching;
using Buildy.BuildingBlocks.Caching;
using Buildy.BuildingBlocks.Domain.MultiTenancy;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Xunit;

namespace Buildy.BuildingBlocks.Caching.Tests;

/// <summary>
/// Two API instances against a real Redis, using the production registration (L2 + pub/sub).
/// Runs only when BUILDY_TEST_REDIS is set, e.g.:
///   docker run -d --name buildy-test-redis -p 6390:6379 redis:7-alpine
///   set BUILDY_TEST_REDIS=localhost:6390
/// </summary>
public sealed class RedisCacheIntegrationTests
{
    private static readonly string? Redis = Environment.GetEnvironmentVariable("BUILDY_TEST_REDIS");
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(25);

    [Fact]
    [Trait("Category", "Integration")]
    public async Task Two_instances_share_entries_isolate_tenants_and_propagate_removals_through_redis()
    {
        if (string.IsNullOrWhiteSpace(Redis))
        {
            return; // Redis not available in this environment.
        }

        var prefix = "buildy-test-" + Guid.NewGuid().ToString("N")[..8];
        await using var node1 = await RedisNode.StartAsync(Redis, prefix);
        await using var node2 = await RedisNode.StartAsync(Redis, prefix);
        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();
        var version = 1;
        var calls = 0;
        ValueTask<int> Factory(CancellationToken _) { calls++; return ValueTask.FromResult(version); }
        string[] tags = ["billing:plan"];

        Assert.Equal(1, await node1.For(tenantA).GetOrCreateAsync("effective-plan", Factory, tags: tags));
        await WaitUntilAsync(
            () => Task.FromResult(node1.HasWrittenToL2),
            TimeSpan.FromSeconds(5),
            "The first instance did not write the cache entry to Redis.");
        Assert.Equal(1, await node2.For(tenantA).GetOrCreateAsync("effective-plan", Factory, tags: tags));
        Assert.Equal(1, calls); // the second instance read it from Redis

        Assert.Equal(-1, await node2.For(tenantB).GetOrCreateAsync("effective-plan", _ => ValueTask.FromResult(-1), tags: tags));

        version = 2;
        await node1.For(tenantA).RemoveByTagAsync("billing:plan");

        // Pub/sub is asynchronous: wait until the other instance drops its L1 copy.
        await WaitUntilAsync(
            async () => await node2.For(tenantA).GetOrCreateAsync("effective-plan", Factory, tags: tags) == 2,
            TimeSpan.FromSeconds(5),
            "The second instance did not observe the Redis invalidation.");
        Assert.Equal(-1, await node2.For(tenantB).GetOrCreateAsync("effective-plan", _ => ValueTask.FromResult(-2), tags: tags));
    }

    private static async Task WaitUntilAsync(
        Func<Task<bool>> condition,
        TimeSpan timeout,
        string failureMessage)
    {
        var started = Stopwatch.GetTimestamp();
        while (!await condition())
        {
            var remaining = timeout - Stopwatch.GetElapsedTime(started);
            if (remaining <= TimeSpan.Zero)
            {
                throw new TimeoutException(failureMessage);
            }

            await Task.Delay(remaining < PollInterval ? remaining : PollInterval);
        }
    }

    private sealed class RedisNode : IAsyncDisposable
    {
        private readonly ServiceProvider _provider;
        private readonly L2WriteSignal _l2WriteSignal;

        private RedisNode(ServiceProvider provider, L2WriteSignal l2WriteSignal)
        {
            _provider = provider;
            _l2WriteSignal = l2WriteSignal;
        }

        public bool HasWrittenToL2 => _l2WriteSignal.HasWritten;

        public static async Task<RedisNode> StartAsync(string redis, string prefix)
        {
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddSingleton<IRedisCacheFeatureFlag>(new EnabledRedisCacheFeatureFlag());
            services.AddBuildyCaching(new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:redis"] = redis,
                    ["Caching:KeyPrefix"] = prefix
                })
                .Build());

            var l2WriteSignal = new L2WriteSignal();
            var cacheDescriptor = services.LastOrDefault(descriptor =>
                descriptor.ServiceType == typeof(IDistributedCache))
                ?? throw new InvalidOperationException("The Redis distributed cache registration was not found.");
            services.Remove(cacheDescriptor);
            services.AddSingleton<IDistributedCache>(provider =>
                new WriteObservedDistributedCache(
                    CreateCacheInstance(provider, cacheDescriptor),
                    l2WriteSignal));

            var provider = services.BuildServiceProvider();
            foreach (var hosted in provider.GetServices<IHostedService>())
            {
                await hosted.StartAsync(CancellationToken.None);
            }

            return new RedisNode(provider, l2WriteSignal);
        }

        private static IDistributedCache CreateCacheInstance(
            IServiceProvider provider,
            ServiceDescriptor descriptor)
        {
            var instance = descriptor.ImplementationInstance
                ?? descriptor.ImplementationFactory?.Invoke(provider)
                ?? (descriptor.ImplementationType is { } implementationType
                    ? ActivatorUtilities.CreateInstance(provider, implementationType)
                    : null);
            return instance as IDistributedCache
                ?? throw new InvalidOperationException("The Redis distributed cache registration is invalid.");
        }

        public ICacheService For(Guid tenantId) =>
            ActivatorUtilities.CreateInstance<HybridCacheService>(_provider, new FixedTenant(tenantId));

        public ValueTask DisposeAsync() => _provider.DisposeAsync();
    }

    private sealed class EnabledRedisCacheFeatureFlag : IRedisCacheFeatureFlag
    {
        public bool IsEnabled => true;
    }

    private sealed class L2WriteSignal
    {
        private readonly TaskCompletionSource _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public bool HasWritten => _completion.Task.IsCompletedSuccessfully;

        public void MarkWritten() => _completion.TrySetResult();
    }

    private sealed class WriteObservedDistributedCache(
        IDistributedCache inner,
        L2WriteSignal writeSignal) : IDistributedCache, IDisposable, IAsyncDisposable
    {
        public byte[]? Get(string key) => inner.Get(key);

        public Task<byte[]?> GetAsync(string key, CancellationToken token = default) =>
            inner.GetAsync(key, token);

        public void Set(string key, byte[] value, DistributedCacheEntryOptions options)
        {
            inner.Set(key, value, options);
            writeSignal.MarkWritten();
        }

        public async Task SetAsync(
            string key,
            byte[] value,
            DistributedCacheEntryOptions options,
            CancellationToken token = default)
        {
            await inner.SetAsync(key, value, options, token);
            writeSignal.MarkWritten();
        }

        public void Refresh(string key) => inner.Refresh(key);

        public Task RefreshAsync(string key, CancellationToken token = default) =>
            inner.RefreshAsync(key, token);

        public void Remove(string key) => inner.Remove(key);

        public Task RemoveAsync(string key, CancellationToken token = default) =>
            inner.RemoveAsync(key, token);

        public void Dispose()
        {
            if (inner is IDisposable disposable)
            {
                disposable.Dispose();
            }
        }

        public async ValueTask DisposeAsync()
        {
            if (inner is IAsyncDisposable asyncDisposable)
            {
                await asyncDisposable.DisposeAsync();
            }
            else if (inner is IDisposable disposable)
            {
                disposable.Dispose();
            }
        }
    }

    private sealed class FixedTenant(Guid tenantId) : ITenantContext
    {
        public Guid TenantId => tenantId;
        public bool IsResolved => true;
    }
}
