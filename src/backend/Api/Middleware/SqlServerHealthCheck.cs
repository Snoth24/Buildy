using System.Data.Common;
using Buildy.BuildingBlocks.Infrastructure.Persistence;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Buildy.Api.Middleware;

public sealed class SqlServerHealthCheck(
    IDbConnectionFactory connectionFactory,
    ILogger<SqlServerHealthCheck> logger) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        try
        {
            await using var connection = connectionFactory.CreateConnection();
            await connection.OpenAsync(cancellationToken);
            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT 1";
            await command.ExecuteScalarAsync(cancellationToken);
            return HealthCheckResult.Healthy();
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception) when (
            exception is DbException or InvalidOperationException or TimeoutException)
        {
            logger.LogError(exception, "SQL Server readiness check failed.");
            return HealthCheckResult.Unhealthy("SQL Server is unavailable.");
        }
    }
}
