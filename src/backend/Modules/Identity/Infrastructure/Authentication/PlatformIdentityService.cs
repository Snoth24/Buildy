using Buildy.BuildingBlocks.Domain.Security;
using Buildy.BuildingBlocks.SharedKernel.Domain;
using Buildy.Modules.Identity.Application.Authentication;
using Buildy.Modules.Identity.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Buildy.Modules.Identity.Infrastructure.Authentication;

public sealed class PlatformIdentityService(
    UserManager<BuildyUser> userManager,
    IPlatformAccessRegistry accessRegistry,
    IJwtTokenService jwtTokenService,
    IOptions<PlatformAccessOptions> options,
    IHostEnvironment environment) : IPlatformIdentityService
{
    public async Task<Result<PlatformAuthenticationSession>> AuthenticateAsync(
        PlatformLoginCommand command,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(command.Email) ||
            string.IsNullOrWhiteSpace(command.Password))
        {
            return InvalidCredentials();
        }

        var user = await userManager.FindByEmailAsync(command.Email.Trim());
        if (user is null || await userManager.IsLockedOutAsync(user))
        {
            return InvalidCredentials();
        }

        if (!await userManager.CheckPasswordAsync(user, command.Password))
        {
            if (await userManager.GetLockoutEnabledAsync(user))
            {
                await userManager.AccessFailedAsync(user);
            }

            return InvalidCredentials();
        }

        if (!user.EmailConfirmed)
        {
            return InvalidCredentials();
        }

        var roles = accessRegistry.GetRolesForUser(user.Id)
            .Where(PlatformRoles.IsKnown)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        if (roles.Length == 0)
        {
            await userManager.ResetAccessFailedCountAsync(user);
            return InvalidCredentials();
        }

        if (user.TwoFactorEnabled)
        {
            if (string.IsNullOrWhiteSpace(command.TwoFactorCode) ||
                !await userManager.VerifyTwoFactorTokenAsync(
                    user,
                    TokenOptions.DefaultAuthenticatorProvider,
                    command.TwoFactorCode))
            {
                if (await userManager.GetLockoutEnabledAsync(user))
                {
                    await userManager.AccessFailedAsync(user);
                }

                return InvalidCredentials();
            }
        }
        else if (!environment.IsDevelopment() || !options.Value.AllowPasswordOnlyInDevelopment)
        {
            await userManager.ResetAccessFailedCountAsync(user);
            return InvalidCredentials();
        }

        await userManager.ResetAccessFailedCountAsync(user);
        return Result<PlatformAuthenticationSession>.Success(
            jwtTokenService.CreatePlatformSession(
                user,
                roles,
                options.Value.AccessTokenMinutes));
    }

    private static Result<PlatformAuthenticationSession> InvalidCredentials() =>
        Result<PlatformAuthenticationSession>.Failure(IdentityErrors.InvalidCredentials);
}
