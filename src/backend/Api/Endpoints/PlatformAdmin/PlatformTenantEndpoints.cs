using Buildy.BuildingBlocks.Domain.Security;
using Buildy.BuildingBlocks.SharedKernel.Domain;
using Buildy.Modules.Identity.Application.PlatformAdmin;
using Buildy.Modules.Identity.Domain.Tenants;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace Buildy.Api.Endpoints.PlatformAdmin;

/// <summary>
/// SA-03: global tenant directory of the platform admin panel. Contract and status codes:
/// docs/platform-admin/api-contracts.md. Every route needs a platform permission
/// (<see cref="PlatformAdminAuthorization"/>); tenant roles never reach them.
/// </summary>
public static class PlatformTenantEndpoints
{
    public static IEndpointRouteBuilder MapPlatformTenantEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var tenants = endpoints.MapGroup("/api/platform/tenants").WithTags("Platform admin");

        tenants.MapGet("/", async Task<Results<Ok<PlatformPage<PlatformTenantListItem>>, BadRequest<ProblemDetails>>> (
            [AsParameters] PlatformTenantSearchRequest request,
            IPlatformTenantDirectory directory,
            CancellationToken cancellationToken) =>
        {
            if (!request.TryParse(out var search, out var invalid))
            {
                return TypedResults.BadRequest(Problem(invalid!, StatusCodes.Status400BadRequest));
            }

            var result = await directory.SearchAsync(search!, cancellationToken);
            return result.IsSuccess
                ? TypedResults.Ok(result.Value!)
                : TypedResults.BadRequest(Problem(result.Error!, StatusCodes.Status400BadRequest));
        })
            .WithName("SearchPlatformTenants")
            .WithSummary("Search every tenant (platform admin)")
            .RequirePlatformPermission(PlatformAdminAuthorization.TenantsRead)
            .Produces<PlatformPage<PlatformTenantListItem>>()
            .ProducesProblem(StatusCodes.Status400BadRequest);

        tenants.MapGet("/{tenantId:guid}", async Task<Results<Ok<PlatformTenantDetail>, NotFound<ProblemDetails>>> (
            Guid tenantId,
            IPlatformTenantDirectory directory,
            CancellationToken cancellationToken) =>
        {
            var result = await directory.GetAsync(tenantId, cancellationToken);
            return result.IsSuccess
                ? TypedResults.Ok(result.Value!)
                : TypedResults.NotFound(Problem(result.Error!, StatusCodes.Status404NotFound));
        })
            .WithName("GetPlatformTenant")
            .WithSummary("Tenant detail (platform admin)")
            .RequirePlatformPermission(PlatformAdminAuthorization.TenantsRead)
            .Produces<PlatformTenantDetail>()
            .ProducesProblem(StatusCodes.Status404NotFound);

        tenants.MapPost("/{tenantId:guid}/suspend", (
            Guid tenantId,
            PlatformTenantStatusRequest request,
            IPlatformTenantDirectory directory,
            ICurrentUser currentUser,
            CancellationToken cancellationToken) =>
            ChangeStatusAsync(
                change => directory.SuspendAsync(change, cancellationToken),
                new PlatformTenantStatusChange(tenantId, request.Reason, currentUser.UserId)))
            .WithName("SuspendPlatformTenant")
            .WithSummary("Suspend a tenant (platform admin)")
            .WithDescription("Members can no longer sign in, refresh or call the API, and the tenant's public sites answer 404. Requires a reason.")
            .RequirePlatformPermission(PlatformAdminAuthorization.TenantsStatusWrite)
            .Produces<PlatformTenantDetail>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        tenants.MapPost("/{tenantId:guid}/reactivate", (
            Guid tenantId,
            PlatformTenantStatusRequest request,
            IPlatformTenantDirectory directory,
            ICurrentUser currentUser,
            CancellationToken cancellationToken) =>
            ChangeStatusAsync(
                change => directory.ReactivateAsync(change, cancellationToken),
                new PlatformTenantStatusChange(tenantId, request.Reason, currentUser.UserId)))
            .WithName("ReactivatePlatformTenant")
            .WithSummary("Reactivate a suspended tenant (platform admin)")
            .RequirePlatformPermission(PlatformAdminAuthorization.TenantsStatusWrite)
            .Produces<PlatformTenantDetail>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        return endpoints;
    }

    private static async Task<Results<Ok<PlatformTenantDetail>, ProblemHttpResult>> ChangeStatusAsync(
        Func<PlatformTenantStatusChange, Task<Result<PlatformTenantDetail>>> change,
        PlatformTenantStatusChange request)
    {
        var result = await change(request);
        if (result.IsSuccess)
        {
            return TypedResults.Ok(result.Value!);
        }

        var status = result.Error!.Code switch
        {
            var code when code == PlatformTenantErrors.TenantNotFound.Code => StatusCodes.Status404NotFound,
            var code when code == PlatformTenantErrors.AlreadySuspended.Code ||
                          code == PlatformTenantErrors.AlreadyActive.Code => StatusCodes.Status409Conflict,
            _ => StatusCodes.Status400BadRequest
        };
        return TypedResults.Problem(result.Error.Description, statusCode: status, title: result.Error.Code);
    }

    private static ProblemDetails Problem(Error error, int status) => new()
    {
        Status = status,
        Title = error.Code,
        Detail = error.Description
    };
}

/// <summary>Query string of <c>GET /api/platform/tenants</c>.</summary>
public sealed record PlatformTenantSearchRequest(
    string? Search,
    string? Status,
    string? Sort,
    bool? Descending,
    int? Page,
    int? PageSize)
{
    public static readonly Error InvalidFilter =
        new("platform.invalid_filter", "status must be active or suspended; sort must be createdAt, name or status.");

    public bool TryParse(out PlatformTenantSearch? search, out Error? error)
    {
        search = null;
        error = null;
        TenantStatus? status = null;
        if (!string.IsNullOrWhiteSpace(Status))
        {
            if (!Enum.TryParse<TenantStatus>(Status, ignoreCase: true, out var parsed) || !Enum.IsDefined(parsed))
            {
                error = InvalidFilter;
                return false;
            }

            status = parsed;
        }

        var sort = PlatformTenantSort.CreatedAt;
        if (!string.IsNullOrWhiteSpace(Sort) &&
            (!Enum.TryParse(Sort, ignoreCase: true, out sort) || !Enum.IsDefined(sort)))
        {
            error = InvalidFilter;
            return false;
        }

        search = new PlatformTenantSearch(
            Search,
            status,
            sort,
            Descending ?? true,
            Page ?? 1,
            PageSize ?? PlatformTenantSearch.DefaultPageSize);
        return true;
    }
}

/// <summary>Body of suspend and reactivate: the reason is mandatory and is audited.</summary>
public sealed record PlatformTenantStatusRequest(string? Reason);
