using Buildy.Modules.Identity.Application.Authentication;
using Buildy.Modules.Identity.Domain.Tenants;
using Buildy.Modules.Identity.Infrastructure.Identity;

namespace Buildy.Modules.Identity.Infrastructure.Authentication;

public interface IJwtTokenService
{
    AuthenticationSession CreateSession(
        BuildyUser user,
        Guid tenantId,
        TenantRole role,
        string refreshToken,
        DateTimeOffset refreshTokenExpiresAt);

    PlatformAuthenticationSession CreatePlatformSession(
        BuildyUser user,
        IReadOnlyCollection<string> platformRoles,
        int accessTokenMinutes);
}
