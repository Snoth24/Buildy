using Buildy.Api.Endpoints.Identity;
using Buildy.BuildingBlocks.Domain.Security;
using Buildy.BuildingBlocks.SharedKernel.Domain;
using Buildy.Modules.Identity.Application.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Buildy.Api.Tests.Identity;

public sealed class PlatformAuthEndpointMetadataTests
{
    [Fact]
    public async Task Only_platform_login_is_exposed_and_it_is_anonymous_and_rate_limited()
    {
        var builder = WebApplication.CreateBuilder();
        IdentityEndpoints.AddIdentityEndpointServices(builder.Services);
        builder.Services.AddScoped<IIdentityService>(_ => throw new NotSupportedException());
        builder.Services.AddScoped<ICurrentUser>(_ => throw new NotSupportedException());
        builder.Services.AddSingleton<IPlatformIdentityService, MetadataOnlyPlatformIdentityService>();
        await using var app = builder.Build();
        app.MapIdentityEndpoints();

        var endpoints = ((IEndpointRouteBuilder)app).DataSources
            .SelectMany(dataSource => dataSource.Endpoints)
            .OfType<RouteEndpoint>()
            .ToArray();
        var platformEndpoints = endpoints
            .Where(endpoint => endpoint.RoutePattern.RawText?.StartsWith(
                "/api/platform/auth/",
                StringComparison.OrdinalIgnoreCase) == true)
            .ToArray();
        var login = Assert.Single(platformEndpoints);

        Assert.Equal("PlatformLogin", login.Metadata.GetMetadata<IEndpointNameMetadata>()!.EndpointName);
        Assert.IsAssignableFrom<IAllowAnonymous>(login.Metadata.GetMetadata<IAllowAnonymous>());
        Assert.Contains(
            login.Metadata.GetOrderedMetadata<EnableRateLimitingAttribute>(),
            metadata => metadata.PolicyName == "platform-login");
    }

    private sealed class MetadataOnlyPlatformIdentityService : IPlatformIdentityService
    {
        public Task<Result<PlatformAuthenticationSession>> AuthenticateAsync(
            PlatformLoginCommand command,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }
}
