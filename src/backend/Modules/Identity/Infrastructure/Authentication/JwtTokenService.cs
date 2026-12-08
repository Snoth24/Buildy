using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Buildy.BuildingBlocks.Domain.MultiTenancy;
using Buildy.BuildingBlocks.Domain.Security;
using Buildy.Modules.Identity.Application.Authentication;
using Buildy.Modules.Identity.Domain.Tenants;
using Buildy.Modules.Identity.Infrastructure.Identity;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace Buildy.Modules.Identity.Infrastructure.Authentication;

public sealed class JwtTokenService(IOptions<JwtOptions> options, TimeProvider timeProvider)
    : IJwtTokenService
{
    public AuthenticationSession CreateSession(
        BuildyUser user,
        Guid tenantId,
        TenantRole role,
        string refreshToken,
        DateTimeOffset refreshTokenExpiresAt)
    {
        var settings = options.Value;
        var now = timeProvider.GetUtcNow();
        var expiresAt = now.AddMinutes(settings.AccessTokenMinutes);
        var roleName = role.ToString();
        var claims = new[]
        {
            new Claim(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new Claim(JwtRegisteredClaimNames.Email, user.Email ?? string.Empty),
            new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
            new Claim(TenantClaimTypes.TenantId, tenantId.ToString()),
            new Claim(ClaimTypes.Role, roleName)
        };
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(settings.SigningKey));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
        var token = new JwtSecurityToken(
            settings.Issuer,
            settings.Audience,
            claims,
            now.UtcDateTime,
            expiresAt.UtcDateTime,
            credentials);

        return new AuthenticationSession(
            new JwtSecurityTokenHandler().WriteToken(token),
            refreshToken,
            expiresAt,
            refreshTokenExpiresAt,
            new UserProfile(user.Id, user.DisplayName, user.Email ?? string.Empty, tenantId, role));
    }

    public PlatformAuthenticationSession CreatePlatformSession(
        BuildyUser user,
        IReadOnlyCollection<string> platformRoles,
        int accessTokenMinutes)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(platformRoles);
        if (accessTokenMinutes is < 1 or > 15 ||
            platformRoles.Count == 0 ||
            platformRoles.Any(role => !PlatformRoles.IsKnown(role)))
        {
            throw new ArgumentException("Platform token settings are invalid.", nameof(platformRoles));
        }

        var settings = options.Value;
        var now = timeProvider.GetUtcNow();
        var expiresAt = now.AddMinutes(accessTokenMinutes);
        var sessionId = Guid.NewGuid().ToString("D");
        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new(JwtRegisteredClaimNames.Jti, sessionId),
            new(PlatformClaimTypes.Session, "true")
        };
        claims.AddRange(platformRoles
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(role => new Claim(PlatformClaimTypes.Role, role)));

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(settings.SigningKey));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
        var token = new JwtSecurityToken(
            settings.Issuer,
            settings.Audience,
            claims,
            now.UtcDateTime,
            expiresAt.UtcDateTime,
            credentials);

        return new PlatformAuthenticationSession(
            new JwtSecurityTokenHandler().WriteToken(token),
            expiresAt,
            user.Id,
            platformRoles.ToArray(),
            sessionId);
    }

    public static string GenerateRefreshToken() =>
        Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(64));

    public static string HashRefreshToken(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
