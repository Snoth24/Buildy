using Microsoft.AspNetCore.Identity;

namespace Buildy.Modules.Identity.Infrastructure.Identity;

public sealed class BuildyUser : IdentityUser<Guid>
{
    public string DisplayName { get; set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>
    /// Set while a platform operator keeps the account locked (SA-04). Unlike the lockout after failed
    /// sign-ins, it also rejects the access tokens already issued, so a third party cannot end a
    /// user's sessions by guessing wrong passwords.
    /// </summary>
    public DateTimeOffset? LockedByPlatformAt { get; set; }

    /// <summary>Access tokens issued before this instant are rejected (SA-04, revoke sessions).</summary>
    public DateTimeOffset? SessionsRevokedAt { get; set; }
}
