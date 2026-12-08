namespace Buildy.BuildingBlocks.Domain.Security;

public interface ICurrentUser
{
    Guid UserId { get; }

    IReadOnlyCollection<string> Roles { get; }

    bool HasPermission(string permission);
}
