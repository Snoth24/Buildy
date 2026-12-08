using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;

namespace Buildy.BuildingBlocks.Infrastructure.Security;

public static class EndpointRouteBuilderExtensions
{
    public static RouteHandlerBuilder RequirePermission(
        this RouteHandlerBuilder builder,
        string permission)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(permission);

        return builder.RequireAuthorization(policy =>
        {
            policy.RequireAuthenticatedUser();
            policy.AddRequirements(new PermissionRequirement(permission));
        });
    }
}
