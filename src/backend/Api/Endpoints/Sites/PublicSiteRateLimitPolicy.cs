using System.Threading.RateLimiting;
using Buildy.Modules.Sites.Application.Options;
using Microsoft.AspNetCore.RateLimiting;

namespace Buildy.Api.Endpoints.Sites;

/// <summary>
/// Anti-abuse limit of the anonymous public site route (Tarea 15B): a fixed window per client IP,
/// sized by <see cref="SitesOptions.PublicRequestsPerMinute"/> (120 by default, 0 disables it).
/// Registered as the named policy <see cref="PolicyName"/> next to the identity-* policies. The
/// client IP is the one ForwardedHeaders resolves: X-Forwarded-For only from trusted proxies.
/// </summary>
public sealed class PublicSiteRateLimitPolicy : IRateLimiterPolicy<string>
{
    public const string PolicyName = "public-site";

    public Func<OnRejectedContext, CancellationToken, ValueTask>? OnRejected { get; } = (context, _) =>
    {
        context.HttpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;
        context.HttpContext.Response.Headers.RetryAfter = "60";
        context.HttpContext.Response.Headers.CacheControl = "no-store";
        return ValueTask.CompletedTask;
    };

    public RateLimitPartition<string> GetPartition(HttpContext httpContext)
    {
        var permits = httpContext.RequestServices.GetRequiredService<SitesOptions>().PublicRequestsPerMinute;
        if (permits <= 0)
        {
            return RateLimitPartition.GetNoLimiter("public-site:unlimited");
        }

        var client = httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        return RateLimitPartition.GetFixedWindowLimiter(
            $"public-site:{client}",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = permits,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
                AutoReplenishment = true
            });
    }
}
