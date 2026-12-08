using Buildy.Api.Endpoints.PlatformAdmin;
using Buildy.BuildingBlocks.Domain.Security;
using Buildy.BuildingBlocks.Infrastructure.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Buildy.Api.Tests.PlatformAdmin;

public sealed class PlatformAuditEndpointMetadataTests
{
    [Fact]
    public async Task Audit_routes_are_read_only_and_protected_by_their_platform_permissions()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Services.AddScoped<IPlatformAuditQueryService, MetadataOnlyPlatformAuditQueryService>();
        builder.Services.AddScoped<IPlatformAuditLogger, MetadataOnlyPlatformAuditLogger>();
        await using var app = builder.Build();
        app.MapPlatformAuditEndpoints();

        var endpoints = ((IEndpointRouteBuilder)app).DataSources
            .SelectMany(dataSource => dataSource.Endpoints)
            .OfType<RouteEndpoint>()
            .ToDictionary(endpoint => endpoint.Metadata.GetMetadata<IEndpointNameMetadata>()!.EndpointName!);
        var expectedPermissions = new Dictionary<string, string>
        {
            ["GetPlatformAudit"] = PlatformPermissions.AuditRead,
            ["GetPlatformSupportAudit"] = PlatformPermissions.AuditReadSupport,
            ["GetPlatformBillingAudit"] = PlatformPermissions.AuditReadBilling
        };

        Assert.Equal(expectedPermissions.Count, endpoints.Count);
        foreach (var (endpointName, permission) in expectedPermissions)
        {
            var endpoint = endpoints[endpointName];
            var policy = Assert.Single(
                endpoint.Metadata.GetOrderedMetadata<AuthorizationPolicy>(),
                candidate => candidate.Requirements.OfType<PermissionRequirement>().Any());

            Assert.Equal(
                permission,
                Assert.Single(policy.Requirements.OfType<PermissionRequirement>()).Permission);
            Assert.Equal(["GET"], endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()!.HttpMethods);
        }
    }

    private sealed class MetadataOnlyPlatformAuditQueryService : IPlatformAuditQueryService
    {
        public Task<PlatformAuditPage> GetPageAsync(
            PlatformAuditCategory? category,
            int page,
            int pageSize,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class MetadataOnlyPlatformAuditLogger : IPlatformAuditLogger
    {
        public Task LogAsync(PlatformAuditEvent auditEvent, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }
}
