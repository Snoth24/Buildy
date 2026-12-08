using Buildy.BuildingBlocks.Domain.Security;

namespace Buildy.BuildingBlocks.Infrastructure.Security;

public sealed class DenyAllPlatformAccessRegistry : IPlatformAccessRegistry
{
    public IReadOnlyCollection<string> GetRolesForUser(Guid userId) =>
        Array.Empty<string>();

    public bool IsSessionRevoked(string sessionId) => true;
}
