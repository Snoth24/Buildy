using Buildy.BuildingBlocks.Application.Caching;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Buildy.BuildingBlocks.Caching;

public static class CachingServiceCollectionExtensions
{
    /// <summary>
    /// Registers <see cref="ICacheService"/> on HybridCache. Uses Redis as L2 when the
    /// <c>ConnectionStrings:{Caching:RedisConnectionName}</c> connection string exists (Aspire
    /// injects <c>ConnectionStrings:redis</c>); otherwise only the in-memory L1 is used.
    /// Replaces any earlier <see cref="ICacheService"/> registration.
    /// </summary>
    public static IServiceCollection AddBuildyCaching(this IServiceCollection services, IConfiguration configuration)
    {
        services.TryAddSingleton<IRedisCacheFeatureFlag, RedisCacheDisabledFeatureFlag>();
        var section = configuration.GetSection(BuildyCachingOptions.SectionName);
        var settings = section.Get<BuildyCachingOptions>() ?? new BuildyCachingOptions();
        services.Configure<BuildyCachingOptions>(section);

        var redisConnection = configuration.GetConnectionString(settings.RedisConnectionName);
        if (!string.IsNullOrWhiteSpace(redisConnection))
        {
            services.AddStackExchangeRedisCache(redis =>
            {
                redis.Configuration = redisConnection;
            });
            var distributedCacheDescriptor = services.LastOrDefault(
                descriptor => descriptor.ServiceType == typeof(IDistributedCache))
                ?? throw new InvalidOperationException("The Redis distributed cache registration was not found.");
            DecorateDistributedCache(services, distributedCacheDescriptor);
            services.TryAddSingleton<ICacheInvalidationBus>(provider => new RedisCacheInvalidationBus(
                redisConnection,
                provider.GetRequiredService<IOptions<BuildyCachingOptions>>(),
                provider.GetRequiredService<ILogger<RedisCacheInvalidationBus>>(),
                provider.GetRequiredService<IRedisCacheFeatureFlag>()));
        }

        services.TryAddSingleton<ICacheInvalidationBus, NullCacheInvalidationBus>();
        services.AddSingleton<CacheInvalidationListener>();
        services.AddHostedService(provider => provider.GetRequiredService<CacheInvalidationListener>());

        services.AddHybridCache(hybrid =>
        {
            hybrid.MaximumKeyLength = 1024;
            hybrid.DefaultEntryOptions = new()
            {
                Expiration = settings.DefaultExpiration,
                LocalCacheExpiration = settings.LocalExpiration
            };
        });

        services.RemoveAll<ICacheService>();
        services.AddScoped<ICacheService, HybridCacheService>();
        return services;
    }

    private static void DecorateDistributedCache(
        IServiceCollection services,
        ServiceDescriptor distributedCacheDescriptor)
    {
        services.Remove(distributedCacheDescriptor);
        services.Add(ServiceDescriptor.Singleton<IDistributedCache>(serviceProvider =>
        {
            var redisCache = CreateCacheInstance(serviceProvider, distributedCacheDescriptor);
            return new RedisFeatureFlagDistributedCache(
                redisCache,
                serviceProvider.GetRequiredService<IRedisCacheFeatureFlag>());
        }));
    }

    private static IDistributedCache CreateCacheInstance(
        IServiceProvider serviceProvider,
        ServiceDescriptor descriptor)
    {
        var instance = descriptor.ImplementationInstance
            ?? descriptor.ImplementationFactory?.Invoke(serviceProvider)
            ?? (descriptor.ImplementationType is { } implementationType
                ? ActivatorUtilities.CreateInstance(serviceProvider, implementationType)
                : null);

        return instance as IDistributedCache
            ?? throw new InvalidOperationException("The Redis distributed cache registration is invalid.");
    }

    private sealed class RedisCacheDisabledFeatureFlag : IRedisCacheFeatureFlag
    {
        public bool IsEnabled => false;
    }
}
