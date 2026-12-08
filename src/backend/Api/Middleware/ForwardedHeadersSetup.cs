using System.Net;
using Microsoft.AspNetCore.HttpOverrides;
using IPNetwork = System.Net.IPNetwork;

namespace Buildy.Api.Middleware;

/// <summary>
/// Real client IP, scheme and host behind the edge (Azure Front Door, Container Apps ingress).
/// X-Forwarded-* is honoured only when the direct peer is a trusted proxy:
/// <list type="bullet">
/// <item><description><c>ForwardedHeaders:KnownNetworks</c>: CIDR ranges of the proxies (e.g. the Front Door back-end range);</description></item>
/// <item><description><c>ForwardedHeaders:KnownProxies</c>: single proxy IPs;</description></item>
/// <item><description><c>ForwardedHeaders:ForwardLimit</c>: proxies in the chain (default 1).</description></item>
/// </list>
/// Loopback stays trusted (ASP.NET default), which is enough for development. With nothing else
/// configured, headers from any other peer are ignored: the limit then sees the edge IP, which is
/// coarse but cannot be spoofed. Trusting everyone would let a client pick a new IP per request.
/// </summary>
public static class ForwardedHeadersSetup
{
    public const string SectionName = "ForwardedHeaders";

    public static IServiceCollection AddBuildyForwardedHeaders(this IServiceCollection services, IConfiguration configuration)
    {
        var section = configuration.GetSection(SectionName);
        var networks = section.GetSection("KnownNetworks").Get<string[]>() ?? [];
        var proxies = section.GetSection("KnownProxies").Get<string[]>() ?? [];
        var forwardLimit = section.GetValue<int?>("ForwardLimit") ?? 1;

        // Parse at startup: a typo in a range must stop the API, not silently trust nobody.
        var parsedNetworks = networks
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Select(value => IPNetwork.TryParse(value.Trim(), out var network)
                ? network
                : throw new InvalidOperationException($"{SectionName}:KnownNetworks has an invalid CIDR range: '{value}'."))
            .ToList();
        var parsedProxies = proxies
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Select(value => IPAddress.TryParse(value.Trim(), out var address)
                ? address
                : throw new InvalidOperationException($"{SectionName}:KnownProxies has an invalid IP address: '{value}'."))
            .ToList();
        if (forwardLimit < 1)
        {
            throw new InvalidOperationException($"{SectionName}:ForwardLimit must be 1 or more.");
        }

        services.Configure<ForwardedHeadersOptions>(options =>
        {
            options.ForwardedHeaders =
                ForwardedHeaders.XForwardedFor |
                ForwardedHeaders.XForwardedProto |
                ForwardedHeaders.XForwardedHost;
            options.ForwardLimit = forwardLimit;
            foreach (var network in parsedNetworks)
            {
                options.KnownIPNetworks.Add(network);
            }

            foreach (var proxy in parsedProxies)
            {
                options.KnownProxies.Add(proxy);
            }
        });

        return services;
    }
}
