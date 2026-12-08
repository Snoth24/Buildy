using Buildy.BuildingBlocks.Domain.Security;
using Buildy.BuildingBlocks.SharedKernel.Domain;
using Buildy.Modules.Identity.Application.PlatformAdmin;
using Buildy.Modules.Identity.Domain.Tenants;
using Buildy.Modules.Identity.Infrastructure.PlatformAdmin;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace Buildy.Api.Endpoints.PlatformAdmin;

/// <summary>
/// SA-05: tenant roles, their effective permissions and the role of one membership. Reading needs
/// <c>platform.memberships.read</c>; changing a role needs <c>platform.memberships.roles.write</c>, an
/// explicit tenant and membership, and a reason (SA-01 matrix). Contract: docs/platform-admin/api-contracts.md.
/// </summary>
public static class PlatformMembershipEndpoints
{
    public static IEndpointRouteBuilder MapPlatformMembershipEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var platform = endpoints.MapGroup("/api/platform").WithTags("Platform admin");

        platform.MapGet("/roles", (IPlatformMembershipDirectory directory) => TypedResults.Ok(directory.GetRoles()))
            .WithName("GetPlatformTenantRoles")
            .WithSummary("Tenant roles and the permissions each one grants (platform admin)")
            .RequirePlatformPermission(PlatformAdminAuthorization.MembershipsRead)
            .Produces<IReadOnlyList<PlatformRoleDefinition>>();

        platform.MapGet("/tenants/{tenantId:guid}/memberships", async Task<Results<Ok<PlatformPage<PlatformMembershipItem>>, BadRequest<ProblemDetails>, NotFound<ProblemDetails>>> (
            Guid tenantId,
            string? role,
            bool? active,
            int? page,
            int? pageSize,
            IPlatformMembershipDirectory directory,
            CancellationToken cancellationToken) =>
        {
            TenantRole? roleFilter = null;
            if (!string.IsNullOrWhiteSpace(role))
            {
                if (!PlatformMembershipDirectory.TryParseRole(role, out var parsed))
                {
                    return TypedResults.BadRequest(Problem(PlatformMembershipErrors.InvalidRole, StatusCodes.Status400BadRequest));
                }

                roleFilter = parsed;
            }

            var result = await directory.SearchAsync(
                tenantId,
                new PlatformMembershipSearch(roleFilter, active, page ?? 1, pageSize ?? PlatformTenantSearch.DefaultPageSize),
                cancellationToken);
            return result.IsSuccess
                ? TypedResults.Ok(result.Value!)
                : TypedResults.NotFound(Problem(result.Error!, StatusCodes.Status404NotFound));
        })
            .WithName("SearchPlatformTenantMemberships")
            .WithSummary("Memberships of one tenant with their effective permissions (platform admin)")
            .RequirePlatformPermission(PlatformAdminAuthorization.MembershipsRead)
            .Produces<PlatformPage<PlatformMembershipItem>>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound);

        platform.MapPut("/tenants/{tenantId:guid}/memberships/{membershipId:guid}/role", async Task<Results<Ok<PlatformRoleChangeResult>, ProblemHttpResult>> (
            Guid tenantId,
            Guid membershipId,
            PlatformRoleChangeRequest request,
            IPlatformMembershipDirectory directory,
            ICurrentUser currentUser,
            CancellationToken cancellationToken) =>
        {
            var result = await directory.ChangeRoleAsync(
                new PlatformRoleChange(tenantId, membershipId, request.Role, request.Reason, currentUser.UserId),
                cancellationToken);
            if (result.IsSuccess)
            {
                return TypedResults.Ok(result.Value!);
            }

            var status = result.Error!.Code switch
            {
                "platform.membership_not_found" => StatusCodes.Status404NotFound,
                "platform.membership_inactive" or "platform.role_unchanged" or
                    "platform.last_owner" or "platform.cannot_target_self" => StatusCodes.Status409Conflict,
                _ => StatusCodes.Status400BadRequest
            };
            return TypedResults.Problem(result.Error.Description, statusCode: status, title: result.Error.Code);
        })
            .WithName("ChangePlatformMembershipRole")
            .WithSummary("Assign a tenant role to one membership (platform admin)")
            .WithDescription("Only Owner, Admin, Editor or Viewer. The tenant keeps an active owner; the member's current token stops working and a refresh carries the new role.")
            .RequirePlatformPermission(PlatformAdminAuthorization.MembershipsRolesWrite)
            .Produces<PlatformRoleChangeResult>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        return endpoints;
    }

    private static ProblemDetails Problem(Error error, int status) => new()
    {
        Status = status,
        Title = error.Code,
        Detail = error.Description
    };
}

/// <summary>Body of the role change: the new tenant role and the audited reason.</summary>
public sealed record PlatformRoleChangeRequest(string? Role, string? Reason);
