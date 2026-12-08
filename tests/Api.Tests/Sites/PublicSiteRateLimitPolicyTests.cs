using System.Net;
using System.Threading.RateLimiting;
using Buildy.Api.Endpoints.Sites;
using Buildy.Modules.Sites.Application.Options;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Buildy.Api.Tests.Sites;

/// <summary>Tarea 15B: the anonymous public site route is limited per client IP.</summary>
public sealed class PublicSiteRateLimitPolicyTests
{
    [Fact]
    public void Each_client_ip_gets_its_own_window_of_requests()
    {
        var policy = new PublicSiteRateLimitPolicy();
        var services = Services(permits: 2);

        var first = policy.GetPartition(Context(services, "203.0.113.10"));
        var limiter = first.Factory(first.PartitionKey);
        Assert.True(limiter.AttemptAcquire().IsAcquired);
        Assert.True(limiter.AttemptAcquire().IsAcquired);
        Assert.False(limiter.AttemptAcquire().IsAcquired);

        var other = policy.GetPartition(Context(services, "203.0.113.11"));
        Assert.NotEqual(first.PartitionKey, other.PartitionKey);
    }

    [Fact]
    public void Zero_disables_the_limit()
    {
        var partition = new PublicSiteRateLimitPolicy().GetPartition(Context(Services(permits: 0), "203.0.113.10"));
        var limiter = partition.Factory(partition.PartitionKey);
        for (var i = 0; i < 1000; i++)
        {
            Assert.True(limiter.AttemptAcquire().IsAcquired);
        }
    }

    [Fact]
    public async Task Rejections_answer_429_with_retry_after()
    {
        var context = Context(Services(permits: 1), "203.0.113.10");
        var lease = new FixedWindowRateLimiter(new FixedWindowRateLimiterOptions { PermitLimit = 1, Window = TimeSpan.FromMinutes(1) })
            .AttemptAcquire();

        await new PublicSiteRateLimitPolicy().OnRejected!(new Microsoft.AspNetCore.RateLimiting.OnRejectedContext
        {
            HttpContext = context,
            Lease = lease
        }, CancellationToken.None);

        Assert.Equal(StatusCodes.Status429TooManyRequests, context.Response.StatusCode);
        Assert.Equal("60", context.Response.Headers.RetryAfter);
        Assert.Equal("no-store", context.Response.Headers.CacheControl);
    }

    private static ServiceProvider Services(int permits) =>
        new ServiceCollection().AddSingleton(new SitesOptions { PublicRequestsPerMinute = permits }).BuildServiceProvider();

    private static DefaultHttpContext Context(IServiceProvider services, string ip)
    {
        var context = new DefaultHttpContext { RequestServices = services };
        context.Connection.RemoteIpAddress = IPAddress.Parse(ip);
        return context;
    }
}
