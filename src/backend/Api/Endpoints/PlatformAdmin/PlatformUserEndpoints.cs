using Buildy.BuildingBlocks.Domain.Security;
using Buildy.BuildingBlocks.SharedKernel.Domain;
using Buildy.Modules.Identity.Application.PlatformAdmin;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace Buildy.Api.Endpoints.PlatformAdmin;

/// <summary>
/// SA-04: global users and memberships of the platform admin panel. Reading needs
/// <c>platform.users.read</c>; every support action needs <c>platform.users.support</c> and a reason
/// (SA-01 matrix). Contract: docs/platform-admin/api-contracts.md.
/// </summary>
public static class PlatformUserEndpoints
{
    public static IEndpointRouteBuilder MapPlatformUserEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var users = endpoints.MapGroup("/api/platform/users").WithTags("Platform admin");

        users.MapGet("/", async Task<Results<Ok<PlatformPage<PlatformUserListItem>>, BadRequest<ProblemDetails>>> (
            [AsParameters] PlatformUserSearchRequest request,
            IPlatformUserDirectory directory,
            CancellationToken cancellationToken) =>
        {
            if (!request.TryParse(out var search))
            {
                return TypedResults.BadRequest(Problem(PlatformUserSearchRequest.InvalidFilter, StatusCodes.Status400BadRequest));
            }

            var result = await directory.SearchAsync(search!, cancellationToken);
            return result.IsSuccess
                ? TypedResults.Ok(result.Value!)
                : TypedResults.BadRequest(Problem(result.Error!, StatusCodes.Status400BadRequest));
        })
            .WithName("SearchPlatformUsers")
            .WithSummary("Search every user account (platform admin); emails are masked")
            .RequirePlatformPermission(PlatformAdminAuthorization.UsersRead)
            .Produces<PlatformPage<PlatformUserListItem>>()
            .ProducesProblem(StatusCodes.Status400BadRequest);

        users.MapGet("/{userId:guid}", async Task<Results<Ok<PlatformUserDetail>, NotFound<ProblemDetails>>> (
            Guid userId,
            IPlatformUserDirectory directory,
            ICurrentUser currentUser,
            CancellationToken cancellationToken) =>
        {
            var result = await directory.GetAsync(userId, currentUser.UserId, cancellationToken);
            return result.IsSuccess
                ? TypedResults.Ok(result.Value!)
                : TypedResults.NotFound(Problem(result.Error!, StatusCodes.Status404NotFound));
        })
            .WithName("GetPlatformUser")
            .WithSummary("Account detail with its memberships in every tenant (platform admin, audited)")
            .RequirePlatformPermission(PlatformAdminAuthorization.UsersRead)
            .Produces<PlatformUserDetail>()
            .ProducesProblem(StatusCodes.Status404NotFound);

        MapAccountAction(users, "/{userId:guid}/lock", "LockPlatformUser",
            "Lock the account: sign-in fails and every session ends at once",
            (directory, change, ct) => directory.LockAsync(change, ct));
        MapAccountAction(users, "/{userId:guid}/unlock", "UnlockPlatformUser",
            "Unlock the account (platform lock or lockout after failed sign-ins)",
            (directory, change, ct) => directory.UnlockAsync(change, ct));
        MapAccountAction(users, "/{userId:guid}/sessions/revoke", "RevokePlatformUserSessions",
            "End every session of the account in every tenant",
            (directory, change, ct) => directory.RevokeSessionsAsync(change, ct));

        users.MapPost("/{userId:guid}/access-email", async Task<Results<NoContent, ProblemHttpResult>> (
            Guid userId,
            PlatformReasonRequest request,
            IPlatformUserDirectory directory,
            ICurrentUser currentUser,
            CancellationToken cancellationToken) =>
        {
            var result = await directory.SendAccessEmailAsync(
                new PlatformUserChange(userId, request.Reason, currentUser.UserId),
                cancellationToken);
            return result.IsSuccess ? TypedResults.NoContent() : ToProblem(result.Error!);
        })
            .WithName("SendPlatformUserAccessEmail")
            .WithSummary("Re-send the existing access flow (password recovery email)")
            .RequirePlatformPermission(PlatformAdminAuthorization.UsersSupport)
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        MapMembershipAction(users, "deactivate", active: false, "DeactivatePlatformMembership",
            "Deactivate one membership; the person's other tenants are not affected");
        MapMembershipAction(users, "activate", active: true, "ActivatePlatformMembership",
            "Reactivate one membership");

        return endpoints;
    }

    private static void MapAccountAction(
        RouteGroupBuilder users,
        string pattern,
        string name,
        string summary,
        Func<IPlatformUserDirectory, PlatformUserChange, CancellationToken, Task<Result<PlatformUserDetail>>> action)
    {
        users.MapPost(pattern, async Task<Results<Ok<PlatformUserDetail>, ProblemHttpResult>> (
            Guid userId,
            PlatformReasonRequest request,
            IPlatformUserDirectory directory,
            ICurrentUser currentUser,
            CancellationToken cancellationToken) =>
        {
            var result = await action(directory, new PlatformUserChange(userId, request.Reason, currentUser.UserId), cancellationToken);
            return result.IsSuccess ? TypedResults.Ok(result.Value!) : ToProblem(result.Error!);
        })
            .WithName(name)
            .WithSummary(summary)
            .RequirePlatformPermission(PlatformAdminAuthorization.UsersSupport)
            .Produces<PlatformUserDetail>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
    }

    private static void MapMembershipAction(RouteGroupBuilder users, string verb, bool active, string name, string summary)
    {
        users.MapPost($"/{{userId:guid}}/memberships/{{membershipId:guid}}/{verb}", async Task<Results<Ok<PlatformUserDetail>, ProblemHttpResult>> (
            Guid userId,
            Guid membershipId,
            PlatformReasonRequest request,
            IPlatformUserDirectory directory,
            ICurrentUser currentUser,
            CancellationToken cancellationToken) =>
        {
            var result = await directory.SetMembershipActiveAsync(
                new PlatformMembershipChange(userId, membershipId, active, request.Reason, currentUser.UserId),
                cancellationToken);
            return result.IsSuccess ? TypedResults.Ok(result.Value!) : ToProblem(result.Error!);
        })
            .WithName(name)
            .WithSummary(summary)
            .RequirePlatformPermission(PlatformAdminAuthorization.UsersSupport)
            .Produces<PlatformUserDetail>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
    }

    private static ProblemHttpResult ToProblem(Error error)
    {
        var status = error.Code switch
        {
            "platform.user_not_found" or "platform.membership_not_found" => StatusCodes.Status404NotFound,
            "platform.user_already_locked" or "platform.user_not_locked" or "platform.user_locked" or
                "platform.membership_already_active" or "platform.membership_already_inactive" or
                "platform.last_owner" or "platform.cannot_target_self" => StatusCodes.Status409Conflict,
            "platform.email_delivery_unavailable" => StatusCodes.Status503ServiceUnavailable,
            _ => StatusCodes.Status400BadRequest
        };
        return TypedResults.Problem(error.Description, statusCode: status, title: error.Code);
    }

    private static ProblemDetails Problem(Error error, int status) => new()
    {
        Status = status,
        Title = error.Code,
        Detail = error.Description
    };
}

/// <summary>Query string of <c>GET /api/platform/users</c>.</summary>
public sealed record PlatformUserSearchRequest(
    string? Search,
    string? Status,
    string? Sort,
    bool? Descending,
    int? Page,
    int? PageSize)
{
    public static readonly Error InvalidFilter =
        new("platform.invalid_filter", "status must be active or locked; sort must be createdAt, displayName or email.");

    public bool TryParse(out PlatformUserSearch? search)
    {
        search = null;
        PlatformUserStatus? status = null;
        if (!string.IsNullOrWhiteSpace(Status))
        {
            if (!Enum.TryParse<PlatformUserStatus>(Status, ignoreCase: true, out var parsed) || !Enum.IsDefined(parsed))
            {
                return false;
            }

            status = parsed;
        }

        var sort = PlatformUserSort.CreatedAt;
        if (!string.IsNullOrWhiteSpace(Sort) &&
            (!Enum.TryParse(Sort, ignoreCase: true, out sort) || !Enum.IsDefined(sort)))
        {
            return false;
        }

        search = new PlatformUserSearch(
            Search,
            status,
            sort,
            Descending ?? true,
            Page ?? 1,
            PageSize ?? PlatformTenantSearch.DefaultPageSize);
        return true;
    }
}

/// <summary>Body of every platform support action: the reason is mandatory and is audited.</summary>
public sealed record PlatformReasonRequest(string? Reason);
