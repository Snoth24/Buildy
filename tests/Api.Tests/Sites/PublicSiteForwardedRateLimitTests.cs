using System.Net;
using Buildy.BuildingBlocks.Application.CQRS;
using Buildy.Modules.Sites.Application.UseCases.PublicSite;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
using Xunit;

namespace Buildy.Api.Tests.Sites;

/// <summary>
/// A2: the public site is limited per real client IP. The whole API pipeline runs (Program.cs);
/// only the page lookup and the background services are replaced, so no database is needed.
/// The direct peer is set by a test header, the way a proxy or a client would reach the API.
/// </summary>
public sealed class PublicSiteForwardedRateLimitTests
{
    private const string TrustedProxy = "10.20.0.5";
    private const string UntrustedPeer = "198.51.100.7";

    [Fact]
    public async Task From_a_trusted_proxy_each_forwarded_client_ip_has_its_own_counter()
    {
        await using var factory = new PublicSiteApiFactory(permitsPerMinute: 2);
        using var client = factory.CreateClient();

        Assert.Equal(HttpStatusCode.OK, await GetAsync(client, TrustedProxy, "203.0.113.1"));
        Assert.Equal(HttpStatusCode.OK, await GetAsync(client, TrustedProxy, "203.0.113.1"));
        Assert.Equal(HttpStatusCode.TooManyRequests, await GetAsync(client, TrustedProxy, "203.0.113.1"));

        Assert.Equal(HttpStatusCode.OK, await GetAsync(client, TrustedProxy, "203.0.113.2"));
        Assert.Equal(HttpStatusCode.OK, await GetAsync(client, TrustedProxy, "203.0.113.2"));
    }

    [Fact]
    public async Task From_an_untrusted_peer_x_forwarded_for_is_ignored()
    {
        await using var factory = new PublicSiteApiFactory(permitsPerMinute: 2);
        using var client = factory.CreateClient();

        // A new spoofed IP on every request must not buy a new window.
        Assert.Equal(HttpStatusCode.OK, await GetAsync(client, UntrustedPeer, "203.0.113.10"));
        Assert.Equal(HttpStatusCode.OK, await GetAsync(client, UntrustedPeer, "203.0.113.11"));
        Assert.Equal(HttpStatusCode.TooManyRequests, await GetAsync(client, UntrustedPeer, "203.0.113.12"));
    }

    [Fact]
    public async Task Over_the_limit_answers_429_with_retry_after_including_robots_and_sitemap()
    {
        await using var factory = new PublicSiteApiFactory(permitsPerMinute: 2);
        using var client = factory.CreateClient();

        Assert.Equal(HttpStatusCode.OK, await GetAsync(client, TrustedProxy, "203.0.113.20", "/robots.txt"));
        Assert.Equal(HttpStatusCode.OK, await GetAsync(client, TrustedProxy, "203.0.113.20", "/sitemap.xml"));

        using var request = Request(TrustedProxy, "203.0.113.20", "/");
        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
        Assert.Equal(TimeSpan.FromSeconds(60), response.Headers.RetryAfter?.Delta);
        Assert.True(response.Headers.CacheControl?.NoStore);
    }

    [Fact]
    public async Task Health_endpoints_are_not_subject_to_the_public_site_policy()
    {
        await using var factory = new PublicSiteApiFactory(permitsPerMinute: 2);
        using var client = factory.CreateClient();

        // Exhaust the public-site window of this client first.
        Assert.Equal(HttpStatusCode.OK, await GetAsync(client, TrustedProxy, "203.0.113.30"));
        Assert.Equal(HttpStatusCode.OK, await GetAsync(client, TrustedProxy, "203.0.113.30"));
        Assert.Equal(HttpStatusCode.TooManyRequests, await GetAsync(client, TrustedProxy, "203.0.113.30"));

        for (var i = 0; i < 5; i++)
        {
            Assert.Equal(HttpStatusCode.OK, await GetAsync(client, TrustedProxy, "203.0.113.30", "/health"));
            Assert.Equal(HttpStatusCode.OK, await GetAsync(client, TrustedProxy, "203.0.113.30", "/alive"));
        }
    }

    private static async Task<HttpStatusCode> GetAsync(HttpClient client, string peer, string forwardedFor, string path = "/")
    {
        using var request = Request(peer, forwardedFor, path);
        using var response = await client.SendAsync(request);
        return response.StatusCode;
    }

    private static HttpRequestMessage Request(string peer, string forwardedFor, string path)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Host = "patitas.buildy.local";
        request.Headers.Add(PeerAddressStartupFilter.HeaderName, peer);
        request.Headers.Add("X-Forwarded-For", forwardedFor);
        return request;
    }

    private sealed class PublicSiteApiFactory(int permitsPerMinute) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("Authentication:Jwt:SigningKey", "test-signing-key-with-at-least-32-characters");
            builder.UseSetting("ConnectionStrings:buildydb", "Server=localhost;Database=Buildy_Api_Test;Integrated Security=true;TrustServerCertificate=true");
            builder.UseSetting("ConnectionStrings:blobs", "UseDevelopmentStorage=true");
            builder.UseSetting("Sites:PublicRequestsPerMinute", permitsPerMinute.ToString(System.Globalization.CultureInfo.InvariantCulture));
            builder.UseSetting("ForwardedHeaders:KnownNetworks:0", "10.20.0.0/16");

            builder.ConfigureTestServices(services =>
            {
                // Outbox, feature-flag refresh and cache listeners would reach SQL Server or Redis.
                foreach (var hostedService in services
                             .Where(descriptor => descriptor.ServiceType == typeof(IHostedService) && IsBuildyService(descriptor))
                             .ToList())
                {
                    services.Remove(hostedService);
                }

                services.RemoveAll<IQueryHandler<GetPublicPageQuery, PublicPageResult>>();
                services.AddScoped<IQueryHandler<GetPublicPageQuery, PublicPageResult>, FixedPageHandler>();
                services.AddSingleton<IStartupFilter, PeerAddressStartupFilter>();

                // No SQL Server here: keep /health about routing, not about the database.
                services.PostConfigure<HealthCheckServiceOptions>(options =>
                {
                    foreach (var registration in options.Registrations.Where(r => r.Name == "sqlserver").ToList())
                    {
                        options.Registrations.Remove(registration);
                    }
                });
            });
        }

        private static bool IsBuildyService(ServiceDescriptor descriptor)
        {
            var type = descriptor.ImplementationType
                ?? descriptor.ImplementationFactory?.Method.DeclaringType
                ?? descriptor.ImplementationInstance?.GetType();
            return type?.Namespace?.StartsWith("Buildy", StringComparison.Ordinal) == true;
        }
    }

    /// <summary>Sets the TCP peer address before any middleware of the API runs.</summary>
    private sealed class PeerAddressStartupFilter : IStartupFilter
    {
        public const string HeaderName = "X-Test-Peer-Address";

        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use((context, nextMiddleware) =>
            {
                if (IPAddress.TryParse(context.Request.Headers[HeaderName], out var peer))
                {
                    context.Connection.RemoteIpAddress = peer;
                }

                return nextMiddleware(context);
            });
            next(app);
        };
    }

    private sealed class FixedPageHandler : IQueryHandler<GetPublicPageQuery, PublicPageResult>
    {
        public Task<PublicPageResult> Handle(GetPublicPageQuery query, CancellationToken cancellationToken) =>
            Task.FromResult(new PublicPageResult(StatusCodes.Status200OK, "<!DOCTYPE html><p>ok</p>", Guid.NewGuid()));
    }
}
