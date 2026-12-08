using Buildy.BuildingBlocks.Domain.Security;
using Microsoft.Extensions.Options;

namespace Buildy.Modules.Identity.Infrastructure.Authentication;

public sealed class ConfigurationPlatformAccessRegistry(
    IOptionsMonitor<PlatformAccessOptions> options) : IPlatformAccessRegistry
{
    public IReadOnlyCollection<string> GetRolesForUser(Guid userId) =>
        options.CurrentValue.Operators
            .FirstOrDefault(grant => Guid.TryParse(grant.UserId, out var id) && id == userId)
            ?.Roles
            .ToArray()
        ?? Array.Empty<string>();

    public bool IsSessionRevoked(string sessionId) =>
        options.CurrentValue.RevokedSessionIds.Contains(
            sessionId,
            StringComparer.OrdinalIgnoreCase);
}
