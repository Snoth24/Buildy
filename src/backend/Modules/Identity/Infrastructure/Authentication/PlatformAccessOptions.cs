using Buildy.BuildingBlocks.Domain.Security;

namespace Buildy.Modules.Identity.Infrastructure.Authentication;

public sealed class PlatformAccessOptions
{
    public const string SectionName = "PlatformAccess";

    public int AccessTokenMinutes { get; set; } = 10;

    public bool AllowPasswordOnlyInDevelopment { get; set; }

    public List<PlatformOperatorGrant> Operators { get; set; } = [];

    public List<string> RevokedSessionIds { get; set; } = [];

    public static bool IsValid(PlatformAccessOptions options)
    {
        if (options.AccessTokenMinutes is < 1 or > 15 ||
            options.Operators is null ||
            options.RevokedSessionIds is null ||
            options.RevokedSessionIds.Any(sessionId => !Guid.TryParse(sessionId, out _)) ||
            options.RevokedSessionIds.Distinct(StringComparer.OrdinalIgnoreCase).Count() != options.RevokedSessionIds.Count)
        {
            return false;
        }

        var userIds = new HashSet<Guid>();
        foreach (var grant in options.Operators)
        {
            if (grant is null ||
                !Guid.TryParse(grant.UserId, out var userId) ||
                !userIds.Add(userId) ||
                grant.Roles is null ||
                grant.Roles.Count == 0 ||
                grant.Roles.Any(role => !PlatformRoles.IsKnown(role)) ||
                grant.Roles.Distinct(StringComparer.OrdinalIgnoreCase).Count() != grant.Roles.Count)
            {
                return false;
            }
        }

        return true;
    }
}

public sealed class PlatformOperatorGrant
{
    public string UserId { get; set; } = string.Empty;

    public List<string> Roles { get; set; } = [];
}
