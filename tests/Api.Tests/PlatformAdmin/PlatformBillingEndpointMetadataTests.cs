using Buildy.Api.Endpoints.PlatformAdmin;
using Buildy.BuildingBlocks.Domain.Security;
using Buildy.BuildingBlocks.Infrastructure.Security;
using Buildy.BuildingBlocks.SharedKernel.Domain;
using Buildy.Modules.Billing.Application.Contracts;
using Buildy.Modules.Billing.Application.Contracts.Admin;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Buildy.Api.Tests.PlatformAdmin;

/// <summary>SA-06: the platform billing routes are protected server-side by platform permissions.</summary>
public sealed class PlatformBillingEndpointMetadataTests
{
    [Fact]
    public async Task Every_platform_billing_route_requires_a_platform_permission()
    {
        var builder = WebApplication.CreateBuilder();
        // Metadata only: the services are never resolved.
        builder.Services.AddScoped<IBillingAdminService>(_ => throw new NotSupportedException());
        builder.Services.AddScoped<ICurrentUser>(_ => throw new NotSupportedException());
        await using var app = builder.Build();
        app.MapPlatformBillingEndpoints();

        var endpoints = ((IEndpointRouteBuilder)app).DataSources
            .SelectMany(source => source.Endpoints)
            .OfType<RouteEndpoint>()
            .ToDictionary(endpoint => endpoint.Metadata.GetMetadata<IEndpointNameMetadata>()!.EndpointName!);
        var expected = new Dictionary<string, string>
        {
            ["PlatformSearchSubscriptions"] = PlatformBillingPermissions.Read,
            ["PlatformSearchPayments"] = PlatformBillingPermissions.Read,
            ["PlatformGetTenantBilling"] = PlatformBillingPermissions.Read,
            ["PlatformConfirmPayment"] = PlatformBillingPermissions.PaymentsConfirm,
            ["PlatformRejectPayment"] = PlatformBillingPermissions.PaymentsConfirm,
            ["PlatformRequestPlanChange"] = PlatformBillingPermissions.SubscriptionsWrite,
            ["PlatformCancelSubscription"] = PlatformBillingPermissions.SubscriptionsWrite
        };

        Assert.Equal(expected.Keys.Order(), endpoints.Keys.Order());
        foreach (var (name, permission) in expected)
        {
            var endpoint = endpoints[name];
            Assert.StartsWith("/api/platform-admin/billing", endpoint.RoutePattern.RawText);
            Assert.Null(endpoint.Metadata.GetMetadata<IAllowAnonymous>());
            var policy = Assert.Single(
                endpoint.Metadata.GetOrderedMetadata<AuthorizationPolicy>(),
                candidate => candidate.Requirements.OfType<PermissionRequirement>().Any());
            Assert.Equal(permission, Assert.Single(policy.Requirements.OfType<PermissionRequirement>()).Permission);
        }
    }

    [Theory]
    [InlineData("Owner")]
    [InlineData("Admin")]
    [InlineData("Editor")]
    [InlineData("Viewer")]
    public void No_tenant_role_grants_a_platform_billing_permission(string role)
    {
        // A tenant Owner (who has billing.manage for its own tenant) cannot reach the platform routes,
        // and therefore cannot confirm its own manual payment.
        Assert.False(RolePermissionMap.HasPermission([role], PlatformBillingPermissions.Read));
        Assert.False(RolePermissionMap.HasPermission([role], PlatformBillingPermissions.SubscriptionsWrite));
        Assert.False(RolePermissionMap.HasPermission([role], PlatformBillingPermissions.PaymentsConfirm));
    }

    [Theory]
    [InlineData("billing.admin.reason_required", StatusCodes.Status400BadRequest)]
    [InlineData("billing.plan_not_found", StatusCodes.Status404NotFound)]
    [InlineData("billing.payment_not_found", StatusCodes.Status404NotFound)]
    [InlineData("billing.admin.subscription_not_found", StatusCodes.Status404NotFound)]
    [InlineData("billing.payment_not_pending", StatusCodes.Status409Conflict)]
    [InlineData("billing.payment_already_pending", StatusCodes.Status409Conflict)]
    [InlineData("billing.admin.payment_cancelled", StatusCodes.Status409Conflict)]
    [InlineData("billing.admin.payment_already_confirmed", StatusCodes.Status409Conflict)]
    public void Billing_errors_map_to_http_statuses(string code, int status)
    {
        Assert.Equal(status, PlatformBillingEndpoints.StatusFor(new Error(code, "x")));
        Assert.NotNull(BillingErrors.PaymentNotFound);
        Assert.NotNull(BillingAdminErrors.ReasonRequired);
    }
}
