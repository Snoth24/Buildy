using Buildy.BuildingBlocks.Application.Caching;
using Buildy.BuildingBlocks.Application.Contracts;
using Buildy.BuildingBlocks.Caching;
using Buildy.BuildingBlocks.Domain.MultiTenancy;
using Buildy.BuildingBlocks.Domain.Security;
using Buildy.Modules.Sites.Application.Abstractions;
using Buildy.Modules.Sites.Application.Caching;
using Buildy.Modules.Sites.Application.Contracts;
using Buildy.Modules.Sites.Application.Mappings;
using Buildy.Modules.Sites.Application.Options;
using Buildy.Modules.Sites.Application.UseCases.Domains;
using Buildy.Modules.Sites.Application.UseCases.Pages;
using Buildy.Modules.Sites.Application.UseCases.Websites;
using Buildy.Modules.Sites.Domain.Constants;
using Buildy.Modules.Sites.Infrastructure.Persistence;
using Buildy.TestingSupport.MultiTenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Buildy.Modules.Sites.Persistence.Tests;

/// <summary>
/// Tarea 14B: the Sites editor reads through <see cref="ICacheService"/> (the production
/// HybridCache registration, memory only). Template catalog is global; website config, SEO and
/// pages are tenant-scoped and refreshed after every edit, publish and unpublish.
/// </summary>
public sealed class SitesCacheTests : IAsyncDisposable
{
    private static readonly SitesOptions Options = new() { BaseDomain = "buildy.test", CustomDomainTarget = "edge.buildy.test" };

    private readonly string _db = Guid.NewGuid().ToString();
    private readonly Guid _tenantA = Guid.NewGuid();
    private readonly Guid _tenantB = Guid.NewGuid();
    private readonly ServiceProvider _cacheProvider;
    private readonly CountingReadQueries _reads;

    public SitesCacheTests()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddBuildyCaching(new ConfigurationBuilder().Build());
        _cacheProvider = services.BuildServiceProvider();
        _reads = new CountingReadQueries(_db);
    }

    public ValueTask DisposeAsync() => _cacheProvider.DisposeAsync();

    [Fact]
    public async Task Website_config_is_cached_and_fresh_after_an_edit()
    {
        var site = await CreateSiteAsync(_tenantA, "clinica");

        Assert.Equal("clinica", (await GetWebsiteAsync(_tenantA, site.Id)).Name);
        Assert.Equal("clinica", (await GetWebsiteAsync(_tenantA, site.Id)).Name);
        Assert.Equal(1, _reads.WebsiteReads);

        await using (var ctx = Db(_tenantA))
        {
            var updated = await new UpdateWebsiteHandler(Tenant(_tenantA), new SitesRepository(ctx), new NullAudit(), Cache(_tenantA))
                .Handle(new UpdateWebsiteCommand(site.Id, "Clínica Patitas", null, null, null, null, null), CancellationToken.None);
            Assert.True(updated.IsSuccess, updated.Error?.Description);
        }

        Assert.Equal("Clínica Patitas", (await GetWebsiteAsync(_tenantA, site.Id)).Name);
        Assert.Equal(2, _reads.WebsiteReads);
    }

    [Fact]
    public async Task Publish_and_unpublish_refresh_the_website_and_its_pages()
    {
        var site = await CreateSiteAsync(_tenantA, "clinica");
        var home = site.Pages.Single();
        await SaveSectionsAsync(_tenantA, home.Id, "Hola");

        Assert.Equal("draft", (await GetWebsiteAsync(_tenantA, site.Id)).Status);
        Assert.False((await GetPageAsync(_tenantA, home.Id))!.IsPublished);

        await using (var ctx = Db(_tenantA))
        {
            var published = await new PublishWebsiteHandler(Tenant(_tenantA), new SitesRepository(ctx), Options, new NullAudit(), Cache(_tenantA))
                .Handle(new PublishWebsiteCommand(site.Id), CancellationToken.None);
            Assert.True(published.IsSuccess, published.Error?.Description);
        }

        Assert.Equal("published", (await GetWebsiteAsync(_tenantA, site.Id)).Status);
        Assert.True((await GetPageAsync(_tenantA, home.Id))!.IsPublished);

        await using (var ctx = Db(_tenantA))
        {
            var unpublished = await new UnpublishWebsiteHandler(Tenant(_tenantA), new SitesRepository(ctx), new NullAudit(), Cache(_tenantA))
                .Handle(new UnpublishWebsiteCommand(site.Id), CancellationToken.None);
            Assert.True(unpublished.IsSuccess, unpublished.Error?.Description);
        }

        Assert.NotEqual("published", (await GetWebsiteAsync(_tenantA, site.Id)).Status);
        Assert.False((await GetPageAsync(_tenantA, home.Id))!.IsPublished);
    }

    [Fact]
    public async Task Page_edits_refresh_the_page_the_page_list_and_the_seo_report()
    {
        var site = await CreateSiteAsync(_tenantA, "clinica");
        var home = site.Pages.Single();

        Assert.DoesNotContain((await GetPageAsync(_tenantA, home.Id))!.Sections, s => s.Props.GetRawText().Contains("Hola"));
        var pagesBefore = await GetPagesAsync(_tenantA, site.Id);
        var reportBefore = await GetSeoReportAsync(_tenantA, site.Id);
        Assert.Contains(reportBefore.Issues, i => i.Code == "description.missing");

        await SaveSectionsAsync(_tenantA, home.Id, "Hola");
        Assert.Contains("Hola", (await GetPageAsync(_tenantA, home.Id))!.Sections.Single().Props.GetRawText());

        await using (var ctx = Db(_tenantA))
        {
            var updated = await new UpdatePageHandler(Tenant(_tenantA), new SitesRepository(ctx), new NullAudit(), Cache(_tenantA))
                .Handle(new UpdatePageCommand(home.Id, "Bienvenida", null, null, "Veterinaria en Lima",
                    "Vacunas, consultas y cirugías para perros y gatos en Lima.", null, null, null), CancellationToken.None);
            Assert.True(updated.IsSuccess, updated.Error?.Description);
        }

        Assert.Equal("Veterinaria en Lima", (await GetPageAsync(_tenantA, home.Id))!.SeoTitle);
        Assert.Equal("Bienvenida", (await GetPagesAsync(_tenantA, site.Id)).Single().Title);
        Assert.NotEqual("Bienvenida", pagesBefore.Single().Title);
        Assert.DoesNotContain((await GetSeoReportAsync(_tenantA, site.Id)).Issues, i => i.Code == "description.missing");

        await using (var ctx = Db(_tenantA))
        {
            var created = await new CreatePageHandler(Tenant(_tenantA), new SitesRepository(ctx), new UnlimitedPlan(), Cache(_tenantA))
                .Handle(new CreatePageCommand(site.Id, "Servicios", null, null), CancellationToken.None);
            Assert.True(created.IsSuccess, created.Error?.Description);
        }

        Assert.Equal(2, (await GetPagesAsync(_tenantA, site.Id)).Count);
        Assert.Equal(2, (await GetWebsiteAsync(_tenantA, site.Id)).Pages.Count);
    }

    [Fact]
    public async Task Domain_changes_and_delete_refresh_the_editor_entries()
    {
        var site = await CreateSiteAsync(_tenantA, "clinica");
        var home = site.Pages.Single();
        Assert.Null((await GetWebsiteAsync(_tenantA, site.Id)).CustomDomain);
        Assert.NotNull(await GetPageAsync(_tenantA, home.Id));

        await using (var ctx = Db(_tenantA))
        {
            var connected = await new ConnectCustomDomainHandler(Tenant(_tenantA), new SitesRepository(ctx), new UnlimitedPlan(), Options, new NullAudit(), Cache(_tenantA))
                .Handle(new ConnectCustomDomainCommand(site.Id, "www.patitas.pe"), CancellationToken.None);
            Assert.True(connected.IsSuccess, connected.Error?.Description);
        }

        Assert.Equal("www.patitas.pe", (await GetWebsiteAsync(_tenantA, site.Id)).CustomDomain);

        await using (var ctx = Db(_tenantA))
        {
            var deleted = await new DeleteWebsiteHandler(Tenant(_tenantA), new SitesRepository(ctx), new UnlimitedPlan(), new NullAudit(), Cache(_tenantA))
                .Handle(new DeleteWebsiteCommand(site.Id), CancellationToken.None);
            Assert.True(deleted.IsSuccess, deleted.Error?.Description);
        }

        Assert.True((await GetWebsiteResultAsync(_tenantA, site.Id)).IsFailure);
        Assert.Null(await GetPageAsync(_tenantA, home.Id));
    }

    [Fact]
    public async Task A_tenant_never_receives_or_invalidates_another_tenants_entries()
    {
        var siteA = await CreateSiteAsync(_tenantA, "clinica");
        var homeA = siteA.Pages.Single();

        // Tenant A warms its entries; tenant B asks for the same ids with the same keys.
        Assert.Equal("clinica", (await GetWebsiteAsync(_tenantA, siteA.Id)).Name);
        Assert.NotNull(await GetPageAsync(_tenantA, homeA.Id));

        Assert.True((await GetWebsiteResultAsync(_tenantB, siteA.Id)).IsFailure);
        Assert.Null(await GetPageAsync(_tenantB, homeA.Id));
        Assert.Empty(await GetPagesAsync(_tenantB, siteA.Id));

        // B's invalidation of the same tags leaves A's entries alone; A still gets its own data.
        var readsBefore = _reads.WebsiteReads;
        await Cache(_tenantB).RemoveByTagAsync(SitesCache.EditorTag(siteA.Id));
        Assert.Equal("clinica", (await GetWebsiteAsync(_tenantA, siteA.Id)).Name);
        Assert.Equal(readsBefore, _reads.WebsiteReads);

        // A's cached "not found" for B's id stays scoped to A as well.
        var siteB = await CreateSiteAsync(_tenantB, "panaderia");
        Assert.True((await GetWebsiteResultAsync(_tenantA, siteB.Id)).IsFailure);
        Assert.Equal("panaderia", (await GetWebsiteAsync(_tenantB, siteB.Id)).Name);
    }

    [Fact]
    public async Task The_template_catalog_is_shared_by_tenants_and_refreshed_by_tag()
    {
        await GetTemplatesAsync(_tenantA, null);
        await GetTemplatesAsync(_tenantB, null);
        await GetTemplatesAsync(_tenantB, "medical");
        Assert.Equal(2, _reads.TemplateReads); // "all" once for both tenants, plus "medical"

        await Cache(_tenantA).RemoveByTagAsync(SitesCache.TemplatesTag);
        await GetTemplatesAsync(_tenantB, null);
        Assert.Equal(3, _reads.TemplateReads);
    }

    // ---- helpers ------------------------------------------------------------------------

    private static TestCurrentTenant Tenant(Guid tenantId) => new(tenantId);

    private ICacheService Cache(Guid tenantId) =>
        ActivatorUtilities.CreateInstance<HybridCacheService>(_cacheProvider, new TenantContext(tenantId));

    private SitesTestDbContext Db(Guid tenantId) =>
        new(new DbContextOptionsBuilder<SitesTestDbContext>().UseInMemoryDatabase(_db).Options, new TestCurrentTenant(tenantId));

    private async Task<WebsiteDto> CreateSiteAsync(Guid tenantId, string slug)
    {
        await using var ctx = Db(tenantId);
        var result = await new CreateWebsiteHandler(Tenant(tenantId), new SitesRepository(ctx), new UnlimitedPlan(), new NullAudit())
            .Handle(new CreateWebsiteCommand(slug, slug, null, null), CancellationToken.None);
        Assert.True(result.IsSuccess, result.Error?.Description);
        return result.Value!;
    }

    private async Task SaveSectionsAsync(Guid tenantId, Guid pageId, string title)
    {
        await using var ctx = Db(tenantId);
        var result = await new SavePageSectionsHandler(Tenant(tenantId), new SitesRepository(ctx), new NoPlanLimits(), Cache(tenantId))
            .Handle(new SavePageSectionsCommand(pageId, [new SectionInput(SectionTypes.Hero, null, $$"""{"title":"{{title}}"}""", null)]), CancellationToken.None);
        Assert.True(result.IsSuccess, result.Error?.Description);
    }

    private Task<BuildingBlocks.SharedKernel.Domain.Result<WebsiteDto>> GetWebsiteResultAsync(Guid tenantId, Guid websiteId) =>
        new GetWebsiteByIdHandler(Tenant(tenantId), _reads, Cache(tenantId))
            .Handle(new GetWebsiteByIdQuery(websiteId), CancellationToken.None);

    private async Task<WebsiteDto> GetWebsiteAsync(Guid tenantId, Guid websiteId)
    {
        var result = await GetWebsiteResultAsync(tenantId, websiteId);
        Assert.True(result.IsSuccess, result.Error?.Description);
        return result.Value!;
    }

    private async Task<PageDto?> GetPageAsync(Guid tenantId, Guid pageId) =>
        (await new GetPageByIdHandler(Tenant(tenantId), _reads, Cache(tenantId))
            .Handle(new GetPageByIdQuery(pageId), CancellationToken.None)).Value;

    private async Task<IReadOnlyList<PageDto>> GetPagesAsync(Guid tenantId, Guid websiteId) =>
        (await new GetWebsitePagesHandler(Tenant(tenantId), _reads, Cache(tenantId))
            .Handle(new GetWebsitePagesQuery(websiteId), CancellationToken.None)).Value!;

    private async Task<Application.Seo.SeoReportDto> GetSeoReportAsync(Guid tenantId, Guid websiteId)
    {
        await using var ctx = Db(tenantId);
        var result = await new GetSeoReportHandler(Tenant(tenantId), new SitesRepository(ctx), Cache(tenantId))
            .Handle(new GetSeoReportQuery(websiteId), CancellationToken.None);
        Assert.True(result.IsSuccess, result.Error?.Description);
        return result.Value!;
    }

    private async Task GetTemplatesAsync(Guid tenantId, string? category)
    {
        var result = await new GetTemplateCatalogHandler(_reads, Cache(tenantId))
            .Handle(new GetTemplateCatalogQuery(category), CancellationToken.None);
        Assert.True(result.IsSuccess);
    }

    /// <summary>
    /// EF stand-in for the Dapper read queries (SQL Server only), pinned to the tenant like the real
    /// ones, counting database reads.
    /// </summary>
    private sealed class CountingReadQueries(string db) : ISitesReadQueries
    {
        public int WebsiteReads { get; private set; }

        public int TemplateReads { get; private set; }

        private SitesTestDbContext Db(Guid tenantId) =>
            new(new DbContextOptionsBuilder<SitesTestDbContext>().UseInMemoryDatabase(db).Options, new TestCurrentTenant(tenantId));

        public async Task<WebsiteDto?> GetWebsiteByIdAsync(Guid tenantId, Guid websiteId, CancellationToken ct = default)
        {
            WebsiteReads++;
            await using var ctx = Db(tenantId);
            var website = await new SitesRepository(ctx).GetWebsiteWithPagesAsync(websiteId, ct);
            return website is null ? null : SiteDtoMapper.ToDto(website);
        }

        public async Task<IReadOnlyList<PageDto>> GetPagesByWebsiteAsync(Guid tenantId, Guid websiteId, CancellationToken ct = default)
        {
            await using var ctx = Db(tenantId);
            var website = await new SitesRepository(ctx).GetWebsiteWithPagesAsync(websiteId, ct);
            return website is null ? [] : website.Pages.OrderBy(p => p.Order).Select(SiteDtoMapper.ToDto).ToList();
        }

        public async Task<PageDto?> GetPageByIdAsync(Guid tenantId, Guid pageId, CancellationToken ct = default)
        {
            await using var ctx = Db(tenantId);
            var page = await new SitesRepository(ctx).GetPageWithSectionsAsync(pageId, ct);
            return page is null ? null : SiteDtoMapper.ToDto(page);
        }

        public Task<IReadOnlyList<TemplateDto>> GetTemplateCatalogAsync(string? category, CancellationToken ct = default)
        {
            TemplateReads++;
            return Task.FromResult<IReadOnlyList<TemplateDto>>([]);
        }

        public Task<PaginatedResult<WebsiteListItemDto>> ListWebsitesAsync(Guid tenantId, int page, int pageSize, string? search, string? status, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<bool> IsSlugAvailableAsync(Guid tenantId, string slug, Guid? excludeWebsiteId, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<SitesDashboardStatsDto> GetDashboardStatsAsync(Guid tenantId, CancellationToken ct = default) =>
            throw new NotSupportedException();
    }

    private sealed class TenantContext(Guid tenantId) : ITenantContext
    {
        public Guid TenantId { get; } = tenantId;
        public bool IsResolved => true;
    }

    private sealed class NullAudit : IAuditLogger
    {
        public Task LogAsync(AuditEntry entry, CancellationToken ct) => Task.CompletedTask;
    }

    private sealed class UnlimitedPlan : IPlanLimitService
    {
        public Task<PlanCheckResult> CheckAsync(PlanLimit limit, int requested = 1, CancellationToken ct = default) =>
            Task.FromResult(new PlanCheckResult(true, limit, 0, int.MaxValue, null));

        public Task<PlanCheckResult> CheckScopedAsync(PlanLimit limit, string scopeKey, int requested = 1, CancellationToken ct = default) =>
            Task.FromResult(new PlanCheckResult(true, limit, 0, int.MaxValue, null));

        public Task RegisterUsageAsync(PlanLimit limit, int amount, CancellationToken ct = default) => Task.CompletedTask;

        public Task RegisterScopedUsageAsync(PlanLimit limit, string scopeKey, int amount, CancellationToken ct = default) => Task.CompletedTask;
    }
}
