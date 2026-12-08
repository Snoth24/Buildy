using Buildy.BuildingBlocks.SharedKernel.Domain;

namespace Buildy.Modules.Identity.Application.Authentication;

public sealed record PlatformLoginCommand(string Email, string Password, string? TwoFactorCode);

public sealed record PlatformAuthenticationSession(
    string AccessToken,
    DateTimeOffset AccessTokenExpiresAt,
    Guid UserId,
    IReadOnlyCollection<string> Roles,
    string SessionId);

public interface IPlatformIdentityService
{
    Task<Result<PlatformAuthenticationSession>> AuthenticateAsync(
        PlatformLoginCommand command,
        CancellationToken cancellationToken);
}
