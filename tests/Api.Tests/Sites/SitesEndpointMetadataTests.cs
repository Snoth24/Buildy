using Buildy.Api.Endpoints.Sites;
using Buildy.BuildingBlocks.Application.CQRS;
using Buildy.BuildingBlocks.Domain.Security;
using Buildy.BuildingBlocks.Infrastructure.Security;
using Buildy.Modules.Sites.Application.Options;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Buildy.Api.Tests.Sites;

public sealed class SitesEndpointMetadataTests
{
    [Fact]
    public async Task Website_endpoints_declare_the_expected_permissions_and_http_contracts()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Services.AddTransient(typeof(IQueryHandler<,>), typeof(MetadataOnlyQueryHandler<,>));
        builder.Services.AddTransient(typeof(ICommandHandler<,>), typeof(MetadataOnlyCommandHandler<,>));
        builder.Services.AddSingleton(new SitesOptions());
        await using var app = builder.Build();
        app.MapSitesEndpoints();

        var endpoints = ((IEndpointRouteBuilder)app).DataSources
            .SelectMany(dataSource => dataSource.Endpoints)
            .OfType<RouteEndpoint>()
            .ToDictionary(endpoint => endpoint.Metadata.GetMetadata<IEndpointNameMetadata>()!.EndpointName!);
        var expectedPermissions = new Dictionary<string, string>
        {
            ["GetWebsiteById"] = Permissions.SitesRead,
            ["GetCanvasObjectUsage"] = Permissions.SitesRead,
            ["SavePageSections"] = Permissions.SitesWrite,
            ["CreateWebsite"] = Permissions.SitesWrite,
            ["UpdateWebsite"] = Permissions.SitesWrite,
            ["DuplicateWebsite"] = Permissions.SitesWrite,
            ["DeleteWebsite"] = Permissions.SitesDelete,
            ["PublishWebsite"] = Permissions.SitesPublish,
            ["UnpublishWebsite"] = Permissions.SitesPublish
        };

        foreach (var (endpointName, permission) in expectedPermissions)
        {
            var endpoint = endpoints[endpointName];
            var policy = Assert.Single(
                endpoint.Metadata.GetOrderedMetadata<AuthorizationPolicy>(),
                candidate => candidate.Requirements.OfType<PermissionRequirement>().Any());

            Assert.Equal(
                permission,
                Assert.Single(policy.Requirements.OfType<PermissionRequirement>()).Permission);
        }

        Assert.Contains(
            StatusCodes.Status201Created,
            endpoints["CreateWebsite"].Metadata.GetOrderedMetadata<IProducesResponseTypeMetadata>()
                .Select(metadata => metadata.StatusCode));
        Assert.Contains(
            StatusCodes.Status404NotFound,
            endpoints["GetWebsiteById"].Metadata.GetOrderedMetadata<IProducesResponseTypeMetadata>()
                .Select(metadata => metadata.StatusCode));

        var publicSite = endpoints["PublicSite"];
        Assert.IsAssignableFrom<IAllowAnonymous>(publicSite.Metadata.GetMetadata<IAllowAnonymous>());
        Assert.Equal(
            [HttpMethods.Get, HttpMethods.Head],
            publicSite.Metadata.GetMetadata<IHttpMethodMetadata>()!.HttpMethods);
    }

    [Fact]
    public void Site_route_permissions_match_the_documented_roles()
    {
        Assert.True(RolePermissionMap.HasPermission(["Owner"], Permissions.SitesRead));
        Assert.True(RolePermissionMap.HasPermission(["Admin"], Permissions.SitesRead));
        Assert.True(RolePermissionMap.HasPermission(["Editor"], Permissions.SitesRead));
        Assert.True(RolePermissionMap.HasPermission(["Viewer"], Permissions.SitesRead));

        foreach (var role in new[] { "Owner", "Admin", "Editor" })
        {
            Assert.True(RolePermissionMap.HasPermission([role], Permissions.SitesWrite));
            Assert.True(RolePermissionMap.HasPermission([role], Permissions.SitesPublish));
        }

        foreach (var role in new[] { "Owner", "Admin" })
        {
            Assert.True(RolePermissionMap.HasPermission([role], Permissions.SitesDelete));
            Assert.True(RolePermissionMap.HasPermission([role], Permissions.DomainsManage));
        }

        Assert.False(RolePermissionMap.HasPermission(["Editor"], Permissions.SitesDelete));
        Assert.False(RolePermissionMap.HasPermission(["Editor"], Permissions.DomainsManage));
        Assert.False(RolePermissionMap.HasPermission(["Viewer"], Permissions.SitesWrite));
        Assert.False(RolePermissionMap.HasPermission(["Viewer"], Permissions.SitesPublish));
    }

    private sealed class MetadataOnlyQueryHandler<TQuery, TResult> : IQueryHandler<TQuery, TResult>
        where TQuery : IQuery<TResult>
    {
        public Task<TResult> Handle(TQuery query, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class MetadataOnlyCommandHandler<TCommand, TResult> : ICommandHandler<TCommand, TResult>
        where TCommand : ICommand<TResult>
    {
        public Task<TResult> Handle(TCommand command, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }
}
