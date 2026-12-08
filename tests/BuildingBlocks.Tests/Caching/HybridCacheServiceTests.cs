using Buildy.BuildingBlocks.Application.Caching;
using Buildy.BuildingBlocks.Caching;
using Buildy.BuildingBlocks.Domain.MultiTenancy;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Internal;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace Buildy.BuildingBlocks.Caching.Tests;

/// <summary>
/// Tarea 14: the cache never serves one tenant's data to another and stays consistent between
/// API instances that share the same L2 (Redis in production, a shared in-memory store here).
/// </summary>
public sealed class HybridCacheServiceTests
{
    private static readonly Guid TenantA = Guid.NewGuid();
    private static readonly Guid TenantB = Guid.NewGuid();

    [Fact]
    public async Task Tenant_entries_with_the_same_key_never_leak_between_tenants()
    {
        var l2 = SharedL2();
        await using var node1 = new Node(l2);
        await using var node2 = new Node(l2);

        var a = await node1.For(TenantA).GetOrCreateAsync("site-settings", _ => ValueTask.FromResult("datos de A"));
        Assert.Equal("datos de A", a);

        // Same key, other tenant, same node and other node: always its own factory.
        Assert.Equal("datos de B", await node1.For(TenantB).GetOrCreateAsync("site-settings", _ => ValueTask.FromResult("datos de B")));
        Assert.Equal("datos de B", await node2.For(TenantB).GetOrCreateAsync("site-settings", _ => ValueTask.FromResult("otro valor")));

        // Tenant A on the second node reuses A's entry from L2.
        Assert.Equal("datos de A", await node2.For(TenantA).GetOrCreateAsync("site-settings", _ => ValueTask.FromResult("no debería llamarse")));
    }

    [Fact]
    public async Task Tenant_scope_without_a_resolved_tenant_fails_instead_of_sharing()
    {
        await using var node = new Node(SharedL2());
        var calls = 0;

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            node.For(null).GetOrCreateAsync("plan", _ => { calls++; return ValueTask.FromResult(1); }));

        Assert.Equal(0, calls);
    }

    [Fact]
    public async Task Global_entries_are_shared_by_all_tenants_and_nodes()
    {
        var l2 = SharedL2();
        await using var node1 = new Node(l2);
        await using var node2 = new Node(l2);
        var calls = 0;
        ValueTask<string> Factory(CancellationToken _) { calls++; return ValueTask.FromResult("catálogo"); }
        var global = new CacheOptions { Scope = CacheScope.Global };

        await node1.For(TenantA).GetOrCreateAsync("templates", Factory, global);
        await node1.For(TenantB).GetOrCreateAsync("templates", Factory, global);
        await node2.For(null).GetOrCreateAsync("templates", Factory, global);

        Assert.Equal(1, calls);
    }

    [Fact]
    public async Task Removing_a_tag_on_one_node_is_seen_immediately_by_the_other_node()
    {
        var l2 = SharedL2();
        var channel = new InMemoryInvalidationHub();
        await using var node1 = await Node.StartAsync(l2, channel);
        await using var node2 = await Node.StartAsync(l2, channel);
        var version = 1;
        ValueTask<int> Factory(CancellationToken _) => ValueTask.FromResult(version);
        string[] tags = ["plans"];

        Assert.Equal(1, await node1.For(TenantA).GetOrCreateAsync("plan", Factory, tags: tags));
        Assert.Equal(1, await node2.For(TenantA).GetOrCreateAsync("plan", Factory, tags: tags));

        version = 2;
        await node1.For(TenantA).RemoveByTagAsync("plans");

        Assert.Equal(2, await node1.For(TenantA).GetOrCreateAsync("plan", Factory, tags: tags));
        Assert.Equal(2, await node2.For(TenantA).GetOrCreateAsync("plan", Factory, tags: tags));
    }

    [Fact]
    public async Task Removing_a_key_on_one_node_is_seen_immediately_by_the_other_node()
    {
        var l2 = SharedL2();
        var channel = new InMemoryInvalidationHub();
        await using var node1 = await Node.StartAsync(l2, channel);
        await using var node2 = await Node.StartAsync(l2, channel);
        var version = 1;
        ValueTask<int> Factory(CancellationToken _) => ValueTask.FromResult(version);

        Assert.Equal(1, await node1.For(TenantA).GetOrCreateAsync("subscription", Factory));
        Assert.Equal(1, await node2.For(TenantA).GetOrCreateAsync("subscription", Factory));

        version = 2;
        await node1.For(TenantA).RemoveAsync("subscription");

        Assert.Equal(2, await node2.For(TenantA).GetOrCreateAsync("subscription", Factory));
        Assert.Equal(2, await node1.For(TenantA).GetOrCreateAsync("subscription", Factory));
    }

    [Fact]
    public async Task Without_the_invalidation_channel_other_nodes_converge_within_the_local_expiration()
    {
        var l2 = SharedL2();
        var localExpiration = TimeSpan.FromMilliseconds(300);
        var timeProvider = new FakeTimeProvider();
        await using var node1 = new Node(l2, localExpiration, fakeTimeProvider: timeProvider);
        await using var node2 = new Node(l2, localExpiration, fakeTimeProvider: timeProvider);
        var version = 1;
        ValueTask<int> Factory(CancellationToken _) => ValueTask.FromResult(version);

        Assert.Equal(1, await node1.For(TenantA).GetOrCreateAsync("subscription", Factory));
        Assert.Equal(1, await node2.For(TenantA).GetOrCreateAsync("subscription", Factory));

        version = 2;
        await node1.For(TenantA).RemoveAsync("subscription");
        Assert.Equal(2, await node1.For(TenantA).GetOrCreateAsync("subscription", Factory));

        timeProvider.Advance(localExpiration);
        Assert.Equal(2, await node2.For(TenantA).GetOrCreateAsync("subscription", Factory));
    }

    [Fact]
    public async Task A_tenant_invalidating_its_tag_does_not_touch_other_tenants()
    {
        await using var node = new Node(SharedL2());
        var calls = new Dictionary<Guid, int> { [TenantA] = 0, [TenantB] = 0 };
        Func<CancellationToken, ValueTask<int>> FactoryFor(Guid tenant) => _ => ValueTask.FromResult(++calls[tenant]);
        string[] tags = ["site:1"];

        await node.For(TenantA).GetOrCreateAsync("page", FactoryFor(TenantA), tags: tags);
        await node.For(TenantB).GetOrCreateAsync("page", FactoryFor(TenantB), tags: tags);

        await node.For(TenantA).RemoveByTagAsync("site:1");
        await node.For(TenantA).RemoveAsync("page");

        Assert.Equal(1, await node.For(TenantB).GetOrCreateAsync("page", FactoryFor(TenantB), tags: tags));
        Assert.Equal(2, await node.For(TenantA).GetOrCreateAsync("page", FactoryFor(TenantA), tags: tags));
    }

    [Fact]
    public async Task Failed_factories_are_not_cached()
    {
        await using var node = new Node(SharedL2());
        var cache = node.For(TenantA);

        await Assert.ThrowsAsync<TimeoutException>(() =>
            cache.GetOrCreateAsync<int>("usage", _ => throw new TimeoutException()));

        Assert.Equal(7, await cache.GetOrCreateAsync("usage", _ => ValueTask.FromResult(7)));
    }

    [Fact]
    public void Registration_uses_redis_only_when_a_connection_string_exists()
    {
        static IServiceProvider Build(Dictionary<string, string?> settings)
        {
            var services = new ServiceCollection();
            var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
            services.AddLogging();
            services.AddSingleton<ITenantContext>(new TestTenantContext(TenantA));
            services.AddBuildyCaching(configuration);
            return services.BuildServiceProvider();
        }

        var withoutRedis = Build([]);
        Assert.Null(withoutRedis.GetService<IDistributedCache>());
        Assert.IsType<HybridCacheService>(withoutRedis.CreateScope().ServiceProvider.GetRequiredService<ICacheService>());

        var withRedis = Build(new() { ["ConnectionStrings:redis"] = "localhost:6379,abortConnect=false,connectTimeout=100" });
        var redisCache = withRedis.GetRequiredService<IDistributedCache>();
        Assert.NotNull(redisCache);
        Assert.Null(redisCache.Get("feature-flag-disabled"));
        redisCache.Set("feature-flag-disabled", [1], new DistributedCacheEntryOptions());
    }

    private static IDistributedCache SharedL2() =>
        new SharedDistributedCache();

    /// <summary>
    /// One API instance: its own HybridCache/L1, sharing the given L2 and, optionally, an
    /// invalidation channel (Redis pub/sub in production).
    /// </summary>
    private sealed class Node : IAsyncDisposable
    {
        private readonly ServiceProvider _provider;

        public Node(
            IDistributedCache sharedL2,
            TimeSpan? localExpiration = null,
            ICacheInvalidationBus? channelBus = null,
            FakeTimeProvider? fakeTimeProvider = null)
        {
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddSingleton(sharedL2);
            if (channelBus is not null)
            {
                services.AddSingleton<ICacheInvalidationBus>(channelBus);
            }

            if (fakeTimeProvider is not null)
            {
                services.Configure<MemoryCacheOptions>(options =>
                    options.Clock = new FakeTimeProviderSystemClock(fakeTimeProvider));
            }

            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Caching:LocalExpiration"] = (localExpiration ?? TimeSpan.FromSeconds(30)).ToString()
                })
                .Build();
            services.AddBuildyCaching(configuration);
            _provider = services.BuildServiceProvider();
        }

        public static async Task<Node> StartAsync(IDistributedCache sharedL2, InMemoryInvalidationHub channel)
        {
            var (bus, subscribed) = channel.Join();
            var node = new Node(sharedL2, channelBus: bus);
            await node._provider.GetRequiredService<CacheInvalidationListener>().StartAsync(CancellationToken.None);
            await subscribed.WaitAsync(TimeSpan.FromSeconds(5));
            return node;
        }

        public ICacheService For(Guid? tenantId) =>
            ActivatorUtilities.CreateInstance<HybridCacheService>(_provider, new TestTenantContext(tenantId));

        public ValueTask DisposeAsync() => _provider.DisposeAsync();
    }

    /// <summary>Delivers each published removal to every other subscribed node, synchronously.</summary>
    private sealed class InMemoryInvalidationHub
    {
        private readonly List<Bus> _buses = [];

        public (ICacheInvalidationBus Bus, Task Subscribed) Join()
        {
            var bus = new Bus(this);
            _buses.Add(bus);
            return (bus, bus.Subscribed);
        }

        private sealed class Bus(InMemoryInvalidationHub hub) : ICacheInvalidationBus
        {
            private Func<CacheInvalidationMessage, Task>? _handler;
            private readonly TaskCompletionSource _subscribed = new(TaskCreationOptions.RunContinuationsAsynchronously);

            public string NodeId { get; } = Guid.NewGuid().ToString("N");
            public Task Subscribed => _subscribed.Task;

            public async Task PublishAsync(bool isTag, string value, CancellationToken ct)
            {
                var message = new CacheInvalidationMessage(NodeId, isTag, value);
                foreach (var other in hub._buses.Where(b => b != this && b._handler is not null))
                {
                    await other._handler!(message);
                }
            }

            public Task SubscribeAsync(Func<CacheInvalidationMessage, Task> handler, CancellationToken ct)
            {
                _handler = handler;
                _subscribed.TrySetResult();
                return Task.CompletedTask;
            }
        }
    }

    private sealed class FakeTimeProviderSystemClock(FakeTimeProvider timeProvider) : ISystemClock
    {
        public DateTimeOffset UtcNow => timeProvider.GetUtcNow();
    }

    private sealed class TestTenantContext(Guid? tenantId) : ITenantContext
    {
        public Guid TenantId => tenantId ?? Guid.Empty;
        public bool IsResolved => tenantId.HasValue;
    }
}
