using System.ComponentModel.DataAnnotations;
using Buildy.BuildingBlocks.Application.Contracts;
using Buildy.BuildingBlocks.Infrastructure.Security;
using Buildy.Modules.Billing.Application.Contracts.Admin;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace Buildy.Api.Endpoints.PlatformAdmin;

/// <summary>
/// Permission of the usage dashboard, as approved in SA-01 (docs/security/platform-admin.md).
/// Same value as Agent A's <c>PlatformPermissions.UsageRead</c>; no tenant role grants it.
/// </summary>
public static class PlatformUsagePermissions
{
    public const string Read = "platform.usage.read";
}

/// <summary>Registers the platform usage dashboard routes (/api/platform-admin/usage), SA-07.</summary>
public static class PlatformUsageEndpoints
{
    public static IEndpointRouteBuilder MapPlatformUsageEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/platform-admin/usage").WithTags("Platform admin - Usage");

        group.MapGet("/overview", async Task<Ok<PlatformUsageOverview>> (
            IPlatformUsageService service,
            CancellationToken cancellationToken) =>
            TypedResults.Ok(await service.GetOverviewAsync(cancellationToken)))
            .WithName("PlatformUsageOverview")
            .WithSummary("Platform usage overview")
            .WithDescription("Tenants by plan in force, subscriptions by status, pending manual payments, quota totals for the current period and how many tenants are near, at or over a quota. From Billing's persisted data; no revenue figures.")
            .RequirePermission(PlatformUsagePermissions.Read);

        group.MapGet("/tenants", async Task<Ok<BillingAdminPage<TenantUsageRow>>> (
            [AsParameters] TenantUsageSearch search,
            IPlatformUsageService service,
            CancellationToken cancellationToken) =>
            TypedResults.Ok(await service.SearchTenantsAsync(
                new TenantUsageQuery(search.TenantId, search.PlanCode, search.MinState, search.Limit, search.Page ?? 1, search.PageSize ?? 25),
                cancellationToken)))
            .WithName("PlatformTenantUsage")
            .WithSummary("Quota consumption by tenant")
            .WithDescription("Tenants with recorded usage, worst quota first. Filters: tenantId, planCode, minState (Ok, Near, AtLimit, Over), limit. Paged (max 100).")
            .RequirePermission(PlatformUsagePermissions.Read);

        return endpoints;
    }

    /// <summary>Query string of GET /tenants.</summary>
    public sealed record TenantUsageSearch(
        Guid? TenantId,
        [property: MaxLength(32)] string? PlanCode,
        QuotaState? MinState,
        PlanLimit? Limit,
        int? Page,
        int? PageSize);
}
