using System.Security.Claims;
using Buildy.BuildingBlocks.Domain.Security;
using Microsoft.AspNetCore.Http;

namespace Buildy.BuildingBlocks.Infrastructure.Security;

public sealed class HttpCurrentUser(
    IHttpContextAccessor httpContextAccessor,
    IPlatformAccessRegistry platformAccessRegistry) : ICurrentUser
{
    public Guid UserId
    {
        get
        {
            var userIdValue = CurrentPrincipal?.FindFirst(ClaimTypes.NameIdentifier)?.Value
                ?? CurrentPrincipal?.FindFirst("sub")?.Value;

            return Guid.TryParse(userIdValue, out var userId) ? userId : Guid.Empty;
        }
    }

    public IReadOnlyCollection<string> Roles =>
        CurrentPrincipal?.Claims
            .Where(claim => claim.Type is ClaimTypes.Role or "role" or "roles")
            .Select(claim => claim.Value)
            .Where(role => !string.IsNullOrWhiteSpace(role))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray()
        ?? Array.Empty<string>();

    public bool HasPermission(string permission)
    {
        if (!PlatformPermissions.IsPlatformPermission(permission))
        {
            return RolePermissionMap.HasPermission(Roles, permission);
        }

        var principal = CurrentPrincipal;
        var sessionId = principal?.FindFirst("jti")?.Value;
        if (principal?.FindFirst(PlatformClaimTypes.Session)?.Value != "true" ||
            UserId == Guid.Empty ||
            string.IsNullOrWhiteSpace(sessionId) ||
            platformAccessRegistry.IsSessionRevoked(sessionId))
        {
            return false;
        }

        var currentRoles = platformAccessRegistry.GetRolesForUser(UserId);
        var tokenRoles = principal.FindAll(PlatformClaimTypes.Role)
            .Select(claim => claim.Value)
            .Where(role => currentRoles.Contains(role, StringComparer.OrdinalIgnoreCase));

        return PlatformRolePermissionMap.HasPermission(tokenRoles, permission);
    }

    private ClaimsPrincipal? CurrentPrincipal => httpContextAccessor.HttpContext?.User;
}
