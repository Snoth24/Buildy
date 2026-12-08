using Buildy.Modules.Identity.Domain.Tenants;
using Buildy.Modules.Identity.Infrastructure.Authentication;
using Buildy.Modules.Identity.Infrastructure.Identity;
using Buildy.Modules.Identity.Infrastructure.Persistence;
using Buildy.TestingSupport.MultiTenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using System.Security.Claims;
using Xunit;

namespace Buildy.Modules.Identity.Persistence.Tests;

public sealed class IdentityDomainTests
{
    [Fact]
    public void Tenant_membership_requires_tenant_and_user_ids()
    {
        Assert.Throws<ArgumentException>(() =>
            new TenantMembership(Guid.NewGuid(), Guid.Empty, Guid.NewGuid(), TenantRole.Owner, DateTimeOffset.UtcNow));
        Assert.Throws<ArgumentException>(() =>
            new TenantMembership(Guid.NewGuid(), Guid.NewGuid(), Guid.Empty, TenantRole.Owner, DateTimeOffset.UtcNow));
    }

    [Fact]
    public void Refresh_token_can_be_used_only_until_expiration_or_revocation()
    {
        var now = DateTimeOffset.UtcNow;
        var token = new RefreshToken(
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            new string('A', 64),
            Guid.NewGuid().ToString(),
            now,
            now.AddDays(7));

        Assert.True(token.IsActive(now));
        Assert.False(token.IsActive(now.AddDays(7)));

        token.Revoke(now);

        Assert.False(token.IsActive(now));
    }

    [Fact]
    public void Access_token_contains_user_tenant_and_membership_role_claims()
    {
        var tenantId = Guid.NewGuid();
        var user = new BuildyUser
        {
            Id = Guid.NewGuid(),
            Email = "owner@example.test",
            DisplayName = "Owner"
        };
        var service = new JwtTokenService(
            Options.Create(new JwtOptions
            {
                Issuer = "Buildy.Tests",
                Audience = "Buildy.Api.Tests",
                SigningKey = new string('k', 48),
                AccessTokenMinutes = 15
            }),
            TimeProvider.System);

        var session = service.CreateSession(
            user,
            tenantId,
            TenantRole.Owner,
            "opaque-refresh-token",
            DateTimeOffset.UtcNow.AddDays(7));
        var token = new System.IdentityModel.Tokens.Jwt.JwtSecurityTokenHandler()
            .ReadJwtToken(session.AccessToken);

        Assert.Equal(user.Id.ToString(), token.Subject);
        Assert.Equal(tenantId.ToString(), token.Claims.Single(claim => claim.Type == "tenant_id").Value);
        Assert.Contains(token.Claims, claim => claim.Type == ClaimTypes.Role && claim.Value == "Owner");
    }

    [Fact]
    public void Refresh_token_hash_is_stable_and_does_not_store_the_plaintext()
    {
        var refreshToken = JwtTokenService.GenerateRefreshToken();
        var hash = JwtTokenService.HashRefreshToken(refreshToken);

        Assert.NotEqual(refreshToken, hash);
        Assert.Equal(hash, JwtTokenService.HashRefreshToken(refreshToken));
        Assert.Equal(64, hash.Length);
    }

    [Fact]
    public void Identity_model_enforces_unique_normalized_emails()
    {
        var options = new DbContextOptionsBuilder<IdentityDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        using var context = new IdentityDbContext(options, new TestCurrentTenant(null));
        var emailIndex = context.Model.FindEntityType(typeof(BuildyUser))!
            .GetIndexes()
            .Single(index => index.Properties.Any(property => property.Name == nameof(BuildyUser.NormalizedEmail)));

        Assert.True(emailIndex.IsUnique);
    }
}
