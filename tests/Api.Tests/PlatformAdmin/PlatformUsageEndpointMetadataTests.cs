using Buildy.Api.Endpoints.PlatformAdmin;
using Buildy.BuildingBlocks.Domain.Security;
using Buildy.BuildingBlocks.Infrastructure.Security;
using Buildy.Modules.Billing.Application.Contracts.Admin;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Buildy.Api.Tests.PlatformAdmin;

/// <summary>SA-07: the usage dashboard routes require platform.usage.read server-side.</summary>
public sealed class PlatformUsageEndpointMetadataTests
{
    [Fact]
    public async Task Every_usage_route_requires_the_platform_usage_permission()
    {
        var builder = WebApplication.CreateBuilder();
        // Metadata only: the service is never resolved.
        builder.Services.AddScoped<IPlatformUsageService>(_ => throw new NotSupportedException());
        await using var app = builder.Build();
        app.MapPlatformUsageEndpoints();

        var endpoints = ((IEndpointRouteBuilder)app).DataSources
            .SelectMany(source => source.Endpoints)
            .OfType<RouteEndpoint>()
            .ToDictionary(endpoint => endpoint.Metadata.GetMetadata<IEndpointNameMetadata>()!.EndpointName!);

        Assert.Equal(["PlatformTenantUsage", "PlatformUsageOverview"], endpoints.Keys.Order());
        foreach (var endpoint in endpoints.Values)
        {
            Assert.StartsWith("/api/platform-admin/usage", endpoint.RoutePattern.RawText);
            Assert.Equal(["GET"], endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()!.HttpMethods);
            Assert.Null(endpoint.Metadata.GetMetadata<IAllowAnonymous>());
            var policy = Assert.Single(
                endpoint.Metadata.GetOrderedMetadata<AuthorizationPolicy>(),
                candidate => candidate.Requirements.OfType<PermissionRequirement>().Any());
            Assert.Equal(
                PlatformUsagePermissions.Read,
                Assert.Single(policy.Requirements.OfType<PermissionRequirement>()).Permission);
        }
    }

    [Theory]
    [InlineData("Owner")]
    [InlineData("Admin")]
    [InlineData("Editor")]
    [InlineData("Viewer")]
    public void No_tenant_role_grants_the_platform_usage_permission(string role)
    {
        Assert.False(RolePermissionMap.HasPermission([role], PlatformUsagePermissions.Read));
    }
}
