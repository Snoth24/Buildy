using Buildy.BuildingBlocks.Domain.MultiTenancy;
using Buildy.BuildingBlocks.Infrastructure.Events;
using Buildy.BuildingBlocks.Infrastructure.Persistence;
using Buildy.TestingSupport.MultiTenancy;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Buildy.BuildingBlocks.Tests;

public sealed class TenantPersistenceConventionTests
{
    [Fact]
    public async Task Global_query_filter_returns_only_records_for_the_resolved_tenant()
    {
        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();
        var databaseName = Guid.NewGuid().ToString();
        await using (var context = CreateContext(tenantA, databaseName))
        {
            await context.Database.EnsureCreatedAsync();
            context.Set<TenantTestEntity>().Add(new TenantTestEntity
            {
                Id = Guid.NewGuid(),
                TenantId = tenantA,
                Name = "tenant-a"
            });
            await context.SaveChangesAsync();
        }

        await using (var context = CreateContext(tenantB, databaseName))
        {
            context.Set<TenantTestEntity>().Add(new TenantTestEntity
            {
                Id = Guid.NewGuid(),
                TenantId = tenantB,
                Name = "tenant-b"
            });
            await context.SaveChangesAsync();
        }

        var tenantARecords = await ReadTenantTestDataAsync(tenantA, databaseName);
        var tenantBRecords = await ReadTenantTestDataAsync(tenantB, databaseName);
        var unresolvedTenantRecords = await ReadTenantTestDataAsync(null, databaseName);

        Assert.Collection(tenantARecords, record => Assert.Equal("tenant-a", record.Name));
        Assert.Collection(tenantBRecords, record => Assert.Equal("tenant-b", record.Name));
        Assert.Empty(unresolvedTenantRecords);
    }

    [Fact]
    public async Task Save_changes_assigns_the_current_tenant_to_new_entities()
    {
        var tenantId = Guid.NewGuid();
        var databaseName = Guid.NewGuid().ToString();
        var entityId = Guid.NewGuid();

        await using (var context = CreateContext(tenantId, databaseName))
        {
            await context.Database.EnsureCreatedAsync();
            context.Set<TenantTestEntity>().Add(new TenantTestEntity
            {
                Id = entityId,
                Name = "assigned-tenant"
            });

            await context.SaveChangesAsync();
        }

        await using var verificationContext = CreateContext(tenantId, databaseName);
        var savedEntity = await verificationContext.Set<TenantTestEntity>().SingleAsync();

        Assert.Equal(tenantId, savedEntity.TenantId);
        Assert.Equal("assigned-tenant", savedEntity.Name);
    }

    [Fact]
    public async Task Save_changes_rejects_tenant_owned_entities_without_a_resolved_tenant()
    {
        await using var context = CreateContext(null, Guid.NewGuid().ToString());
        await context.Database.EnsureCreatedAsync();
        context.Set<TenantTestEntity>().Add(new TenantTestEntity
        {
            Id = Guid.NewGuid(),
            Name = "unresolved-tenant"
        });

        await Assert.ThrowsAsync<InvalidOperationException>(() => context.SaveChangesAsync());
    }

    private static TenantDbContext CreateContext(Guid? tenantId, string databaseName)
    {
        var options = new DbContextOptionsBuilder<TenantDbContext>()
            .UseInMemoryDatabase(databaseName)
            .Options;

        return new TenantDbContext(options, new TestCurrentTenant(tenantId));
    }

    private static async Task<List<TenantTestEntity>> ReadTenantTestDataAsync(
        Guid? tenantId,
        string databaseName)
    {
        await using var context = CreateContext(tenantId, databaseName);
        return await context.Set<TenantTestEntity>()
            .AsNoTracking()
            .ToListAsync();
    }

    private sealed class TenantDbContext(
        DbContextOptions<TenantDbContext> options,
        ICurrentTenant currentTenant)
        : ModuleDbContext(options, currentTenant, EmptyDomainEventDispatcher.Instance)
    {
        protected override string SchemaName => "tests";

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<TenantTestEntity>().HasKey(entity => entity.Id);
            base.OnModelCreating(modelBuilder);
        }
    }

    private sealed class TestCurrentTenant(Guid? tenantId) : ICurrentTenant
    {
        public Guid? TenantId { get; } = tenantId;
    }
}
