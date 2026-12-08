using Buildy.Modules.Identity.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Buildy.Modules.Identity.Infrastructure.FeatureFlags;

internal sealed class DatabaseRedisCacheFeatureFlagRefreshService(
    IServiceScopeFactory serviceScopeFactory,
    DatabaseRedisCacheFeatureFlagState state,
    ILogger<DatabaseRedisCacheFeatureFlagRefreshService> logger) : BackgroundService
{
    private static readonly TimeSpan RefreshInterval = TimeSpan.FromSeconds(30);

    public override async Task StartAsync(CancellationToken cancellationToken)
    {
        await RefreshAsync(cancellationToken);
        await base.StartAsync(cancellationToken);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(RefreshInterval);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await RefreshAsync(stoppingToken);
            }
            catch (SqlException exception) when (exception.IsTransient)
            {
                logger.LogWarning(
                    exception,
                    "Could not refresh the Redis cache feature flag from the database; keeping the last known value.");
            }
        }
    }

    private async Task RefreshAsync(CancellationToken cancellationToken)
    {
        await using var scope = serviceScopeFactory.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var enabled = await dbContext.PlatformFeatureFlags
            .AsNoTracking()
            .Where(flag => flag.Name == PlatformFeatureFlagNames.RedisCacheEnabled)
            .Select(flag => (bool?)flag.IsEnabled)
            .SingleOrDefaultAsync(cancellationToken);

        if (enabled is null)
        {
            throw new InvalidOperationException(
                $"The '{PlatformFeatureFlagNames.RedisCacheEnabled}' feature flag is missing. Apply Identity migrations before starting the API.");
        }

        if (state.SetEnabled(enabled.Value))
        {
            logger.LogInformation(
                "Redis distributed cache is {State} according to the platform feature flag.",
                enabled.Value ? "enabled" : "disabled");
        }
    }
}
