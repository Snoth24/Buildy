using Buildy.BuildingBlocks.Domain.MultiTenancy;
using Buildy.BuildingBlocks.Infrastructure.Events;
using Buildy.Modules.Sites.Domain.Entities;
using Buildy.Modules.Sites.Infrastructure.Persistence;
using Buildy.TestingSupport;
using Buildy.TestingSupport.MultiTenancy;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Buildy.Modules.Sites.Persistence.Tests;

public sealed class SitesTenantIsolationTests : TenantIsolationTestBase<SitesTestDbContext>
{
    [Fact]
    public async Task Tenant_queries_only_return_its_own_websites_and_pages()
    {
        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();
        var databaseName = Guid.NewGuid().ToString();
        await SeedTenantTestDataAsync(tenantA, tenantB, databaseName);

        await using (var ctxA = CreateContext(tenantA, databaseName))
        {
            var siteA = Website.Create(tenantA, "Vet A", "mi-sitio").Value!;
            siteA.AddPage("Inicio", string.Empty, isHome: true);
            ctxA.Websites.Add(siteA);
            await ctxA.SaveChangesAsync();
        }

        await using (var ctxB = CreateContext(tenantB, databaseName))
        {
            var siteB = Website.Create(tenantB, "Restaurante B", "restaurante-b").Value!;
            siteB.AddPage("Inicio", string.Empty, isHome: true);
            ctxB.Websites.Add(siteB);
            await ctxB.SaveChangesAsync();
        }

        var tenantARecords = await ReadTenantTestDataAsync(tenantA, databaseName);
        var tenantBRecords = await ReadTenantTestDataAsync(tenantB, databaseName);
        var anonymousRecords = await ReadTenantTestDataAsync(null, databaseName);

        Assert.Collection(tenantARecords, record => Assert.Equal("tenant-a", record.Name));
        Assert.Collection(tenantBRecords, record => Assert.Equal("tenant-b", record.Name));
        Assert.Empty(anonymousRecords);

        await using var readA = CreateContext(tenantA, databaseName);
        var websitesA = await readA.Websites.Include(w => w.Pages).ToListAsync();
        Assert.Single(websitesA);
        Assert.Equal("Vet A", websitesA[0].Name);
        Assert.Single(websitesA[0].Pages);

        await using var readB = CreateContext(tenantB, databaseName);
        var websitesB = await readB.Websites.Include(w => w.Pages).ToListAsync();
        Assert.Single(websitesB);
        Assert.Equal("Restaurante B", websitesB[0].Name);
        Assert.Single(websitesB[0].Pages);

        await using var unresolved = CreateContext(null, databaseName);
        Assert.Empty(await unresolved.Websites.ToListAsync());
    }

    [Fact]
    public async Task Tenant_cannot_write_websites_owned_by_another_tenant()
    {
        var currentTenantId = Guid.NewGuid();
        var otherTenantId = Guid.NewGuid();

        await using var context = CreateContext(currentTenantId, Guid.NewGuid().ToString());
        var foreignSite = Website.Create(otherTenantId, "Foreign", "foreign-site").Value!;
        context.Websites.Add(foreignSite);

        await Assert.ThrowsAsync<InvalidOperationException>(() => context.SaveChangesAsync());
    }

    [Fact]
    public async Task Global_templates_are_accessible_to_all_tenants()
    {
        var databaseName = Guid.NewGuid().ToString();
        var tenantA = Guid.NewGuid();

        await using (var seedCtx = CreateContext(null, databaseName))
        {
            await TemplateSeeder.SeedAsync(seedCtx);
        }

        await using var ctxA = CreateContext(tenantA, databaseName);
        var templates = await ctxA.Templates.Where(t => t.IsActive).ToListAsync();
        Assert.Equal(5, templates.Count);
    }

    protected override SitesTestDbContext CreateContext(Guid? tenantId, string databaseName)
    {
        var options = new DbContextOptionsBuilder<SitesTestDbContext>()
            .UseInMemoryDatabase(databaseName)
            .Options;

        return new SitesTestDbContext(options, new TestCurrentTenant(tenantId));
    }
}

public sealed class SitesTestDbContext(
    DbContextOptions<SitesTestDbContext> options,
    ICurrentTenant currentTenant) : SitesDbContext(options, currentTenant, EmptyDomainEventDispatcher.Instance)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<TenantTestEntity>().HasKey(entity => entity.Id);
        base.OnModelCreating(modelBuilder);
    }
}
