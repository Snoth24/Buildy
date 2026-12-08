using Buildy.BuildingBlocks.Application.Caching;
using Buildy.BuildingBlocks.Domain.MultiTenancy;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.Options;

namespace Buildy.BuildingBlocks.Caching;

/// <summary>
/// <see cref="ICacheService"/> over <see cref="HybridCache"/> (L1 memory + L2 Redis).
/// <list type="bullet">
/// <item><see cref="CacheScope.Tenant"/> keys and tags are prefixed with the resolved tenant id;
/// without a resolved tenant the call fails instead of falling back to a shared entry.</item>
/// <item><see cref="CacheScope.Global"/> keys and tags are shared by all tenants.</item>
/// <item>Removals are applied to L1 and L2 and published on <see cref="ICacheInvalidationBus"/> so
/// the other API instances drop their L1 copy right away.</item>
/// <item>Removing a key or tag affects the global entry and, when a tenant is resolved, that
/// tenant's entry only. A tenant can never invalidate another tenant's data.</item>
/// </list>
/// </summary>
public sealed class HybridCacheService(
    HybridCache cache,
    ITenantContext tenantContext,
    ICacheInvalidationBus invalidationBus,
    IOptions<BuildyCachingOptions> options) : ICacheService
{
    private const int MaxKeyLength = 512;
    private readonly BuildyCachingOptions _options = options.Value;

    public async Task<T> GetOrCreateAsync<T>(
        string key,
        Func<CancellationToken, ValueTask<T>> factory,
        CacheOptions? cacheOptions = null,
        IEnumerable<string>? tags = null,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(factory);
        var scope = cacheOptions?.Scope ?? CacheScope.Tenant;
        var prefix = ScopePrefix(scope);
        var fullKey = prefix + Validate(key, nameof(key));
        var fullTags = tags?
            .Select(tag => prefix + "tag:" + Validate(tag, nameof(tags)))
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        var expiration = cacheOptions?.Expiration is { } requested && requested > TimeSpan.Zero
            ? requested
            : _options.DefaultExpiration;
        var entryOptions = new HybridCacheEntryOptions
        {
            Expiration = expiration,
            LocalCacheExpiration = expiration < _options.LocalExpiration ? expiration : _options.LocalExpiration
        };

        return await cache.GetOrCreateAsync(
            fullKey,
            factory,
            static (state, token) => state(token),
            entryOptions,
            fullTags,
            ct);
    }

    public async Task RemoveAsync(string key, CancellationToken ct = default)
    {
        var clean = Validate(key, nameof(key));
        await RemoveKeyAsync(GlobalPrefix + clean, ct);
        if (TryTenantPrefix() is { } tenantPrefix)
        {
            await RemoveKeyAsync(tenantPrefix + clean, ct);
        }
    }

    public async Task RemoveByTagAsync(string tag, CancellationToken ct = default)
    {
        var clean = Validate(tag, nameof(tag));
        await RemoveTagAsync(GlobalPrefix + "tag:" + clean, ct);
        if (TryTenantPrefix() is { } tenantPrefix)
        {
            await RemoveTagAsync(tenantPrefix + "tag:" + clean, ct);
        }
    }

    private async Task RemoveKeyAsync(string fullKey, CancellationToken ct)
    {
        await cache.RemoveAsync(fullKey, ct);
        await invalidationBus.PublishAsync(isTag: false, fullKey, ct);
    }

    private async Task RemoveTagAsync(string fullTag, CancellationToken ct)
    {
        await cache.RemoveByTagAsync(fullTag, ct);
        await invalidationBus.PublishAsync(isTag: true, fullTag, ct);
    }

    private string GlobalPrefix => $"{_options.KeyPrefix}:g:";

    private string ScopePrefix(CacheScope scope) => scope switch
    {
        CacheScope.Global => GlobalPrefix,
        CacheScope.Tenant => TryTenantPrefix() ?? throw new InvalidOperationException(
            "Tenant-scoped cache entries require a resolved tenant. Use CacheScope.Global for shared data."),
        _ => throw new ArgumentOutOfRangeException(nameof(scope))
    };

    private string? TryTenantPrefix() =>
        tenantContext.IsResolved && tenantContext.TenantId != Guid.Empty
            ? $"{_options.KeyPrefix}:t:{tenantContext.TenantId:N}:"
            : null;

    private static string Validate(string value, string paramName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value, paramName);
        if (value.Length > MaxKeyLength)
        {
            throw new ArgumentException($"Cache keys and tags are limited to {MaxKeyLength} characters.", paramName);
        }

        return value;
    }
}
