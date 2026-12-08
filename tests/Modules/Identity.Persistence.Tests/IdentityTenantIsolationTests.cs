using Buildy.BuildingBlocks.Domain.MultiTenancy;
using Buildy.Modules.Identity.Domain.Tenants;
using Buildy.Modules.Identity.Infrastructure.Identity;
using Buildy.Modules.Identity.Infrastructure.Persistence;
using Buildy.TestingSupport;
using Buildy.TestingSupport.MultiTenancy;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Buildy.Modules.Identity.Persistence.Tests;

public sealed class IdentityTenantIsolationTests : TenantIsolationTestBase<IdentityTestDbContext>
{
    [Fact]
    public async Task Tenant_queries_only_return_its_own_records()
    {
        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();
        var databaseName = Guid.NewGuid().ToString();
        await SeedTenantTestDataAsync(tenantA, tenantB, databaseName);

        var tenantARecords = await ReadTenantTestDataAsync(tenantA, databaseName);
        var tenantBRecords = await ReadTenantTestDataAsync(tenantB, databaseName);
        var anonymousRecords = await ReadTenantTestDataAsync(null, databaseName);

        Assert.Collection(tenantARecords, record => Assert.Equal("tenant-a", record.Name));
        Assert.Collection(tenantBRecords, record => Assert.Equal("tenant-b", record.Name));
        Assert.Empty(anonymousRecords);
    }

    [Fact]
    public async Task Tenant_cannot_write_records_owned_by_another_tenant()
    {
        var currentTenantId = Guid.NewGuid();
        var otherTenantId = Guid.NewGuid();

        await using var context = CreateContext(currentTenantId, Guid.NewGuid().ToString());
        context.Set<TenantTestEntity>().Add(new TenantTestEntity
        {
            Id = Guid.NewGuid(),
            TenantId = otherTenantId,
            Name = "foreign"
        });

        await Assert.ThrowsAsync<InvalidOperationException>(() => context.SaveChangesAsync());
    }

    [Fact]
    public async Task Tenant_id_is_assigned_when_a_tenant_owned_record_is_inserted()
    {
        var tenantId = Guid.NewGuid();
        await using var context = CreateContext(tenantId, Guid.NewGuid().ToString());
        await context.Database.EnsureCreatedAsync();
        var record = new TenantTestEntity { Id = Guid.NewGuid(), Name = "assigned" };
        context.Set<TenantTestEntity>().Add(record);

        await context.SaveChangesAsync();

        Assert.Equal(tenantId, record.TenantId);
    }

    [Fact]
    public async Task Tenant_memberships_are_filtered_by_the_active_tenant()
    {
        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();
        var databaseName = Guid.NewGuid().ToString();
        var userA = Guid.NewGuid();
        var userB = Guid.NewGuid();

        await using (var context = CreateContext(tenantA, databaseName))
        {
            context.Users.Add(new BuildyUser { Id = userA, UserName = "a@example.test" });
            context.Tenants.Add(new Tenant(tenantA, "Tenant A", DateTimeOffset.UtcNow));
            context.TenantMemberships.Add(new TenantMembership(
                Guid.NewGuid(),
                tenantA,
                userA,
                TenantRole.Owner,
                DateTimeOffset.UtcNow));
            await context.SaveChangesAsync();
        }

        await using (var context = CreateContext(tenantB, databaseName))
        {
            context.Users.Add(new BuildyUser { Id = userB, UserName = "b@example.test" });
            context.Tenants.Add(new Tenant(tenantB, "Tenant B", DateTimeOffset.UtcNow));
            context.TenantMemberships.Add(new TenantMembership(
                Guid.NewGuid(),
                tenantB,
                userB,
                TenantRole.Owner,
                DateTimeOffset.UtcNow));
            await context.SaveChangesAsync();
        }

        await using var tenantAContext = CreateContext(tenantA, databaseName);
        var memberships = await tenantAContext.TenantMemberships.ToListAsync();

        Assert.Single(memberships);
        Assert.Equal(tenantA, memberships[0].TenantId);
    }

    protected override IdentityTestDbContext CreateContext(Guid? tenantId, string databaseName)
    {
        var options = new DbContextOptionsBuilder<IdentityTestDbContext>()
            .UseInMemoryDatabase(databaseName)
            .Options;

        return new IdentityTestDbContext(options, new TestCurrentTenant(tenantId));
    }
}

public sealed class IdentityTestDbContext(
    DbContextOptions<IdentityTestDbContext> options,
    ICurrentTenant currentTenant) : IdentityDbContext(options, currentTenant)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<TenantTestEntity>().HasKey(entity => entity.Id);
        base.OnModelCreating(modelBuilder);
    }
}
