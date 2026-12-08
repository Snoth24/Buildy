namespace Buildy.BuildingBlocks.Domain.Security;

public static class PlatformRoles
{
    public const string SuperAdmin = "platform.superadmin";
    public const string Support = "platform.support";
    public const string Billing = "platform.billing";

    public static IReadOnlyCollection<string> All { get; } = Array.AsReadOnly(new[]
    {
        SuperAdmin,
        Support,
        Billing
    });

    public static bool IsKnown(string role) =>
        All.Contains(role, StringComparer.OrdinalIgnoreCase);
}

public static class PlatformClaimTypes
{
    public const string Role = "platform_role";
    public const string Session = "platform_session";
}

public interface IPlatformAccessRegistry
{
    IReadOnlyCollection<string> GetRolesForUser(Guid userId);

    bool IsSessionRevoked(string sessionId);
}
