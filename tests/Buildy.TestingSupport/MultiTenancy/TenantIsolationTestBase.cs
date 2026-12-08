using Buildy.TestingSupport.MultiTenancy;
using Microsoft.EntityFrameworkCore;

namespace Buildy.TestingSupport;

public abstract class TenantIsolationTestBase<TContext>
    where TContext : DbContext
{
    protected abstract TContext CreateContext(Guid? tenantId, string databaseName);

    protected async Task SeedTenantTestDataAsync(
        Guid tenantA,
        Guid tenantB,
        string databaseName)
    {
        await using (var context = CreateContext(tenantA, databaseName))
        {
            await context.Database.EnsureDeletedAsync();
            await context.Database.EnsureCreatedAsync();
            context.Set<TenantTestEntity>().Add(new TenantTestEntity
            {
                Id = Guid.NewGuid(),
                TenantId = tenantA,
                Name = "tenant-a"
            });
            await context.SaveChangesAsync();
        }

        await using var tenantBContext = CreateContext(tenantB, databaseName);
        tenantBContext.Set<TenantTestEntity>().Add(new TenantTestEntity
        {
            Id = Guid.NewGuid(),
            TenantId = tenantB,
            Name = "tenant-b"
        });
        await tenantBContext.SaveChangesAsync();
    }

    protected async Task<List<TenantTestEntity>> ReadTenantTestDataAsync(
        Guid? tenantId,
        string databaseName)
    {
        await using var context = CreateContext(tenantId, databaseName);
        return await context.Set<TenantTestEntity>()
            .AsNoTracking()
            .ToListAsync();
    }
}
