using Buildy.BuildingBlocks.Domain.MultiTenancy;
using Buildy.BuildingBlocks.Infrastructure.Events;
using Buildy.Modules.Billing.Infrastructure.Persistence;
using Buildy.TestingSupport;
using Buildy.TestingSupport.MultiTenancy;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Buildy.Modules.Billing.Persistence.Tests;

public sealed class BillingTenantIsolationTests : TenantIsolationTestBase<BillingTestDbContext>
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

    protected override BillingTestDbContext CreateContext(Guid? tenantId, string databaseName)
    {
        var options = new DbContextOptionsBuilder<BillingTestDbContext>()
            .UseInMemoryDatabase(databaseName)
            .Options;

        return new BillingTestDbContext(options, new TestCurrentTenant(tenantId));
    }
}

public sealed class BillingTestDbContext(
    DbContextOptions<BillingTestDbContext> options,
    ICurrentTenant currentTenant) : BillingDbContext(options, currentTenant, EmptyDomainEventDispatcher.Instance)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<TenantTestEntity>().HasKey(entity => entity.Id);
        base.OnModelCreating(modelBuilder);
    }
}
