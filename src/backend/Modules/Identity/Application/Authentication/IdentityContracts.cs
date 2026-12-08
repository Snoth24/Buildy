using Buildy.BuildingBlocks.SharedKernel.Domain;
using Buildy.Modules.Identity.Domain.Tenants;

namespace Buildy.Modules.Identity.Application.Authentication;

public sealed record RegisterUserCommand(
    string TenantName,
    string DisplayName,
    string Email,
    string Password);

public sealed record LoginCommand(string Email, string Password, Guid? TenantId);

public sealed record PasswordResetCommand(string Email, string Token, string NewPassword);

public sealed record UserProfile(Guid Id, string DisplayName, string Email, Guid TenantId, TenantRole Role);

public sealed record AuthenticationSession(
    string AccessToken,
    string RefreshToken,
    DateTimeOffset AccessTokenExpiresAt,
    DateTimeOffset RefreshTokenExpiresAt,
    UserProfile User);

public interface IIdentityService
{
    Task<Result<AuthenticationSession>> RegisterAsync(
        RegisterUserCommand command,
        CancellationToken cancellationToken);

    Task<Result<AuthenticationSession>> LoginAsync(
        LoginCommand command,
        CancellationToken cancellationToken);

    Task<Result<AuthenticationSession>> RefreshAsync(
        string refreshToken,
        CancellationToken cancellationToken);

    Task<Result> RevokeRefreshTokenAsync(
        string refreshToken,
        CancellationToken cancellationToken);

    Task<Result> RequestPasswordResetAsync(
        string email,
        CancellationToken cancellationToken);

    Task<Result> ResetPasswordAsync(
        PasswordResetCommand command,
        CancellationToken cancellationToken);

    Task<Result<UserProfile>> GetProfileAsync(Guid userId, CancellationToken cancellationToken);

    Task<Result<UserProfile>> UpdateProfileAsync(
        Guid userId,
        string displayName,
        CancellationToken cancellationToken);

    Task<Result<UserProfile>> GetTenantUserAsync(Guid userId, CancellationToken cancellationToken);

    Task<Result> ChangeTenantRoleAsync(
        Guid userId,
        TenantRole role,
        bool requesterIsOwner,
        CancellationToken cancellationToken);
}

public interface IIdentityEmailSender
{
    Task<Result> SendPasswordResetAsync(
        string email,
        string token,
        CancellationToken cancellationToken);
}
