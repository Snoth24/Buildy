using System.Security.Claims;
using System.Text.Json;
using Buildy.BuildingBlocks.Domain.MultiTenancy;
using Buildy.BuildingBlocks.Domain.Security;
using Buildy.BuildingBlocks.Infrastructure.Security;
using Buildy.Modules.Identity.Infrastructure.Audit;
using Buildy.Modules.Identity.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Buildy.Modules.Identity.Persistence.Tests;

public sealed class PlatformAuditTests
{
    [Fact]
    public async Task Logger_persists_success_and_failure_without_personal_or_secret_fields()
    {
        var actorId = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        var sessionId = Guid.NewGuid().ToString("D");
        var accessRegistry = new TestPlatformAccessRegistry(actorId, [PlatformRoles.Support]);
        var accessor = CreateAccessor(actorId, sessionId);
        var currentUser = new HttpCurrentUser(accessor, accessRegistry);
        await using var dbContext = CreateDbContext(tenantId);
        var logger = new PlatformAuditLogger(
            dbContext,
            currentUser,
            accessRegistry,
            accessor,
            new FixedTimeProvider(new DateTimeOffset(2026, 12, 7, 18, 0, 0, TimeSpan.Zero)));

        await logger.LogAsync(
            new PlatformAuditEvent(
                PlatformAuditCategory.Support,
                PlatformPermissions.UsersSupport,
                PlatformAuditActions.UserLocked,
                "user",
                Guid.NewGuid(),
                tenantId,
                Guid.NewGuid(),
                PlatformAuditOutcome.Succeeded,
                "verified support request"),
            CancellationToken.None);
        await logger.LogAsync(
            new PlatformAuditEvent(
                PlatformAuditCategory.Support,
                PlatformPermissions.UsersSupport,
                PlatformAuditActions.UserUnlocked,
                "user",
                Guid.NewGuid(),
                tenantId,
                Guid.NewGuid(),
                PlatformAuditOutcome.Failed,
                "operation rejected"),
            CancellationToken.None);

        var page = await new PlatformAuditQueryService(dbContext, currentUser)
            .GetPageAsync(PlatformAuditCategory.Support, 1, 100, CancellationToken.None);
        var serialized = JsonSerializer.Serialize(page);

        Assert.Equal(2, page.TotalCount);
        Assert.All(page.Items, record =>
        {
            Assert.Equal(actorId, record.ActorUserId);
            Assert.Equal(tenantId, record.TargetTenantId);
            Assert.Equal(new DateTimeOffset(2026, 12, 7, 18, 0, 0, TimeSpan.Zero), record.OccurredAtUtc);
            Assert.False(string.IsNullOrWhiteSpace(record.CorrelationId));
        });
        Assert.Contains(page.Items, record => record.Outcome == PlatformAuditOutcome.Succeeded);
        Assert.Contains(page.Items, record => record.Outcome == PlatformAuditOutcome.Failed);
        Assert.DoesNotContain("email", serialized, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("password", serialized, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("token", serialized, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Logger_rejects_tenant_sessions_and_invalid_category_permission_pairs()
    {
        var actorId = Guid.NewGuid();
        var sessionId = Guid.NewGuid().ToString("D");
        var accessRegistry = new TestPlatformAccessRegistry(actorId, [PlatformRoles.Support]);
        var tenantAccessor = CreateAccessor(actorId, sessionId, platformSession: false);
        await using var dbContext = CreateDbContext(null);
        var logger = new PlatformAuditLogger(
            dbContext,
            new HttpCurrentUser(tenantAccessor, accessRegistry),
            accessRegistry,
            tenantAccessor,
            TimeProvider.System);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            logger.LogAsync(
                CreateEvent(PlatformAuditCategory.Support, PlatformPermissions.UsersSupport),
                CancellationToken.None));

        await Assert.ThrowsAsync<ArgumentException>(() =>
            logger.LogAsync(
                CreateEvent(PlatformAuditCategory.Support, PlatformPermissions.BillingRead),
                CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            logger.LogAsync(
                new PlatformAuditEvent(
                    PlatformAuditCategory.Support,
                    PlatformPermissions.UsersSupport,
                    PlatformAuditActions.UserLocked,
                    "user",
                    Guid.NewGuid(),
                    Guid.NewGuid(),
                    Guid.NewGuid(),
                    PlatformAuditOutcome.Succeeded),
                CancellationToken.None));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            logger.LogAsync(
                CreateEvent(
                    PlatformAuditCategory.Billing,
                    PlatformPermissions.BillingRead),
                CancellationToken.None));
        Assert.Empty(dbContext.ChangeTracker.Entries());

        var activeAccessor = CreateAccessor(actorId, sessionId);
        var revokedRegistry = new TestPlatformAccessRegistry(actorId, [PlatformRoles.Support], isRevoked: true);
        var revokedLogger = new PlatformAuditLogger(
            dbContext,
            new HttpCurrentUser(activeAccessor, revokedRegistry),
            revokedRegistry,
            activeAccessor,
            TimeProvider.System);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            revokedLogger.LogAsync(
                CreateEvent(PlatformAuditCategory.Support, PlatformPermissions.UsersSupport),
                CancellationToken.None));

        var changedRolesRegistry = new TestPlatformAccessRegistry(actorId, [PlatformRoles.Billing]);
        var staleRoleLogger = new PlatformAuditLogger(
            dbContext,
            new HttpCurrentUser(activeAccessor, changedRolesRegistry),
            changedRolesRegistry,
            activeAccessor,
            TimeProvider.System);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            staleRoleLogger.LogAsync(
                CreateEvent(PlatformAuditCategory.Support, PlatformPermissions.UsersSupport),
                CancellationToken.None));
    }

    [Fact]
    public async Task Audit_queries_are_page_limited_and_category_scoped_to_reader_permissions()
    {
        var actorId = Guid.NewGuid();
        var sessionId = Guid.NewGuid().ToString("D");
        var accessRegistry = new TestPlatformAccessRegistry(actorId, [PlatformRoles.Support]);
        var accessor = CreateAccessor(actorId, sessionId);
        var currentUser = new HttpCurrentUser(accessor, accessRegistry);
        await using var dbContext = CreateDbContext(Guid.NewGuid());
        var logger = new PlatformAuditLogger(
            dbContext,
            currentUser,
            accessRegistry,
            accessor,
            TimeProvider.System);

        await logger.LogAsync(
            CreateEvent(PlatformAuditCategory.Support, PlatformPermissions.UsersSupport),
            CancellationToken.None);
        await logger.LogAsync(
            CreateEvent(
                PlatformAuditCategory.Billing,
                PlatformPermissions.BillingRead,
                PlatformAuditOutcome.Failed),
            CancellationToken.None);

        var queryService = new PlatformAuditQueryService(dbContext, currentUser);
        var supportPage = await queryService.GetPageAsync(
            PlatformAuditCategory.Support,
            1,
            1,
            CancellationToken.None);

        Assert.Equal(1, supportPage.TotalCount);
        Assert.Single(supportPage.Items);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            queryService.GetPageAsync(
                PlatformAuditCategory.Billing,
                1,
                10,
                CancellationToken.None));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            queryService.GetPageAsync(null, 1, 10, CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            queryService.GetPageAsync(PlatformAuditCategory.Support, 1, 101, CancellationToken.None));

        var superAdminRegistry = new TestPlatformAccessRegistry(actorId, [PlatformRoles.SuperAdmin]);
        var superAdminAccessor = CreateAccessor(
            actorId,
            sessionId,
            platformRole: PlatformRoles.SuperAdmin);
        var allCategoriesPage = await new PlatformAuditQueryService(
                dbContext,
                new HttpCurrentUser(superAdminAccessor, superAdminRegistry))
            .GetPageAsync(null, 1, 100, CancellationToken.None);
        Assert.Equal(2, allCategoriesPage.TotalCount);

        var tenantAccessor = CreateAccessor(
            actorId,
            sessionId,
            platformSession: false,
            platformRole: null);
        var tenantQueryService = new PlatformAuditQueryService(
            dbContext,
            new HttpCurrentUser(tenantAccessor, accessRegistry));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            tenantQueryService.GetPageAsync(
                PlatformAuditCategory.Support,
                1,
                10,
                CancellationToken.None));
    }

    [Fact]
    public async Task Platform_audit_records_cannot_be_updated_or_deleted()
    {
        await using var dbContext = CreateDbContext(null);
        var entityType = dbContext.Model.GetEntityTypes()
            .Single(candidate => candidate.ClrType.Name == "PlatformAuditLog");
        var auditLog = Activator.CreateInstance(entityType.ClrType, nonPublic: true)!;
        var entry = dbContext.Entry(auditLog);
        entry.Property("Id").CurrentValue = Guid.NewGuid();
        entry.Property("ActorUserId").CurrentValue = Guid.NewGuid();
        entry.Property("Permission").CurrentValue = PlatformPermissions.UsersSupport;
        entry.Property("Action").CurrentValue = "test.action";
        entry.Property("ResourceType").CurrentValue = "test-resource";
        entry.Property("Category").CurrentValue = PlatformAuditCategory.Support;
        entry.Property("Outcome").CurrentValue = PlatformAuditOutcome.Succeeded;
        entry.Property("OccurredAtUtc").CurrentValue = DateTimeOffset.UtcNow;
        entry.Property("CorrelationId").CurrentValue = Guid.NewGuid().ToString("N");
        dbContext.Add(auditLog);
        await dbContext.SaveChangesAsync();

        entry.State = EntityState.Modified;
        await Assert.ThrowsAsync<InvalidOperationException>(() => dbContext.SaveChangesAsync());

        entry.State = EntityState.Deleted;
        await Assert.ThrowsAsync<InvalidOperationException>(() => dbContext.SaveChangesAsync());
    }

    private static PlatformAuditEvent CreateEvent(
        PlatformAuditCategory category,
        string permission,
        PlatformAuditOutcome outcome = PlatformAuditOutcome.Succeeded) =>
        new(
            category,
            permission,
            "test.action",
            "test-resource",
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            outcome);

    private static HttpContextAccessor CreateAccessor(
        Guid userId,
        string sessionId,
        bool platformSession = true,
        string? platformRole = PlatformRoles.Support)
    {
        var claims = new List<Claim>
        {
            new("sub", userId.ToString("D")),
            new("jti", sessionId)
        };
        if (platformSession)
        {
            claims.Add(new Claim(PlatformClaimTypes.Session, "true"));
        }

        if (platformRole is not null)
        {
            claims.Add(new Claim(PlatformClaimTypes.Role, platformRole));
        }
        else
        {
            claims.Add(new Claim(ClaimTypes.Role, "Owner"));
            claims.Add(new Claim("tenant_id", Guid.NewGuid().ToString("D")));
        }

        return new HttpContextAccessor
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(claims, "Bearer"))
            }
        };
    }

    private static IdentityDbContext CreateDbContext(Guid? currentTenantId)
    {
        var options = new DbContextOptionsBuilder<IdentityDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .Options;
        return new IdentityDbContext(options, new TestCurrentTenant(currentTenantId));
    }

    private sealed class TestCurrentTenant(Guid? tenantId) : ICurrentTenant
    {
        public Guid? TenantId { get; } = tenantId;
    }

    private sealed class TestPlatformAccessRegistry(
        Guid userId,
        IReadOnlyCollection<string> roles,
        bool isRevoked = false) : IPlatformAccessRegistry
    {
        public IReadOnlyCollection<string> GetRolesForUser(Guid requestedUserId) =>
            requestedUserId == userId ? roles : Array.Empty<string>();

        public bool IsSessionRevoked(string sessionId) => isRevoked;
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
