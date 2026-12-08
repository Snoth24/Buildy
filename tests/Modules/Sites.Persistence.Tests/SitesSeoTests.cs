using Buildy.BuildingBlocks.Application.Contracts;
using Buildy.BuildingBlocks.Domain.Security;
using Buildy.BuildingBlocks.SharedKernel.Domain;
using Buildy.Modules.Sites.Application.Contracts;
using Buildy.Modules.Sites.Application.Options;
using Buildy.Modules.Sites.Application.Seo;
using Buildy.Modules.Sites.Application.UseCases.Pages;
using Buildy.Modules.Sites.Application.UseCases.PublicSite;
using Buildy.Modules.Sites.Application.UseCases.Websites;
using Buildy.Modules.Sites.Domain.Constants;
using Buildy.Modules.Sites.Domain.Errors;
using Buildy.Modules.Sites.Infrastructure.Persistence;
using Buildy.TestingSupport.MultiTenancy;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Buildy.Modules.Sites.Persistence.Tests;

/// <summary>
/// Tarea 12: page SEO editing and validation, editor warnings, published metadata, sitemap.xml
/// and robots.txt.
/// </summary>
public sealed class SitesSeoTests
{
    private static readonly SitesOptions Options = new() { BaseDomain = "buildy.test" };

    private readonly string _db = Guid.NewGuid().ToString();
    private readonly Guid _tenant = Guid.NewGuid();

    // ---- editing ------------------------------------------------------------------------

    [Fact]
    public async Task Page_seo_is_saved_and_the_slug_is_normalized()
    {
        var site = await CreateSiteAsync("clinica");
        var page = await AddPageAsync(site.Id, "Servicios");

        var updated = await UpdateAsync(page.Id, title: "Nuestros servicios", slug: "Nuestros Servicios",
            seoTitle: "Servicios veterinarios en Lima", seoDescription: "Vacunas, consultas y cirugías para tu mascota.",
            keywords: "veterinaria, vacunas", noIndex: true, ogImage: "https://cdn.example/og.png");

        Assert.True(updated.IsSuccess, updated.Error?.Description);
        var dto = updated.Value!;
        Assert.Equal("Nuestros servicios", dto.Title);
        Assert.Equal("nuestros-servicios", dto.Slug);
        Assert.Equal("Servicios veterinarios en Lima", dto.SeoTitle);
        Assert.Equal("veterinaria, vacunas", dto.SeoKeywords);
        Assert.True(dto.NoIndex);
        Assert.Equal("https://cdn.example/og.png", dto.OgImageUrl);

        // Omitted fields stay as they are; an empty image removes it.
        var cleared = await UpdateAsync(page.Id, ogImage: string.Empty);
        Assert.Equal("Servicios veterinarios en Lima", cleared.Value!.SeoTitle);
        Assert.Null(cleared.Value.OgImageUrl);
    }

    [Theory]
    [InlineData("servicios", "Sites.PageSlugAlreadyInUse")]
    [InlineData("api", "Sites.Validation")]
    [InlineData("media", "Sites.Validation")]
    [InlineData("---", "Sites.Validation")]
    public async Task Duplicate_and_reserved_page_urls_are_rejected(string slug, string expectedCode)
    {
        var site = await CreateSiteAsync("con-urls");
        await AddPageAsync(site.Id, "Servicios");
        var contact = await AddPageAsync(site.Id, "Contacto");

        var result = await UpdateAsync(contact.Id, slug: slug);

        Assert.Equal(expectedCode, result.Error!.Code);
    }

    [Fact]
    public async Task Invalid_seo_values_are_rejected()
    {
        var site = await CreateSiteAsync("invalidos");
        var home = site.Pages[0].Id;

        Assert.Equal("Sites.Validation", (await UpdateAsync(home, slug: "inicio")).Error!.Code); // home is always "/"
        Assert.Equal("Sites.Validation", (await UpdateAsync(home, seoTitle: new string('a', SeoRules.MaxTitleLength + 1))).Error!.Code);
        Assert.Equal("Sites.Validation", (await UpdateAsync(home, seoDescription: new string('a', SeoRules.MaxDescriptionLength + 1))).Error!.Code);
        Assert.Equal("Sites.Validation", (await UpdateAsync(home, ogImage: "javascript:alert(1)")).Error!.Code);
        Assert.Equal("Sites.Validation", (await UpdateAsync(home, ogImage: "http://insecure.example/a.png")).Error!.Code);
        Assert.Equal("Sites.Validation", (await UpdateAsync(home, title: " ")).Error!.Code);
        Assert.True((await UpdateAsync(home, ogImage: "/media/og.png")).IsSuccess);
    }

    [Fact]
    public async Task Another_tenant_cannot_edit_a_page()
    {
        var site = await CreateSiteAsync("ajeno");
        var intruder = new SitesSeoTests(_db, Guid.NewGuid());

        Assert.Equal(SiteErrors.PageNotFound, (await intruder.UpdateAsync(site.Pages[0].Id, seoTitle: "Hackeado")).Error);
    }

    // ---- editor warnings ----------------------------------------------------------------

    [Fact]
    public async Task Seo_report_warns_about_titles_descriptions_alt_texts_and_noindex_home()
    {
        var site = await CreateSiteAsync("reporte");
        var home = site.Pages[0].Id;
        var about = await AddPageAsync(site.Id, "Nosotros");
        var services = await AddPageAsync(site.Id, "Servicios");

        await UpdateAsync(home, seoTitle: new string('t', 70), seoDescription: string.Empty, noIndex: true);
        await UpdateAsync(about.Id, seoTitle: "Mismo título", seoDescription: "Una descripción suficientemente larga para los buscadores de hoy.");
        await UpdateAsync(services.Id, seoTitle: "Mismo título", seoDescription: "Corta");
        await SaveSectionsAsync(services.Id,
            new SectionInput(SectionTypes.Image, null, """{"imageUrl":"https://cdn.example/a.png","alt":""}""", null),
            new SectionInput(SectionTypes.Gallery, null, """{"items":[{"imageUrl":"https://cdn.example/1.png","caption":"Consultorio"},{"imageUrl":"https://cdn.example/2.png"}]}""", null),
            new SectionInput(SectionTypes.Image, null, """{"imageUrl":"https://cdn.example/oculta.png"}""", null, IsVisible: false));

        await using var ctx = Db();
        var report = (await new GetSeoReportHandler(new TestCurrentTenant(_tenant), new SitesRepository(ctx))
            .Handle(new GetSeoReportQuery(site.Id), CancellationToken.None)).Value!;

        IEnumerable<string> Codes(Guid pageId) => report.Issues.Where(i => i.PageId == pageId).Select(i => i.Code);

        Assert.Contains("title.tooLong", Codes(home));
        Assert.Contains("description.missing", Codes(home));
        Assert.Contains("home.noIndex", Codes(home));
        Assert.Contains("title.duplicate", Codes(about.Id));
        Assert.Contains("title.duplicate", Codes(services.Id));
        Assert.DoesNotContain("description.tooShort", Codes(about.Id));
        Assert.Contains("description.tooShort", Codes(services.Id));

        var altIssues = report.Issues.Where(i => i.Code == "image.altMissing").ToList();
        Assert.Equal(2, altIssues.Count); // image without alt + 2nd gallery item; captions count, hidden sections do not
        Assert.Contains(altIssues, i => i.Message.Contains("imagen 2", StringComparison.Ordinal));
        Assert.All(altIssues, i => Assert.NotNull(i.SectionId));
        Assert.Equal(report.Issues.Count(i => i.Severity == SeoSeverity.Warning), report.WarningCount);
        Assert.Equal(0, report.ErrorCount);
    }

    // ---- published output ---------------------------------------------------------------

    [Fact]
    public async Task Published_pages_carry_seo_metadata_after_republishing()
    {
        var site = await CreateSiteAsync("metadatos");
        var home = site.Pages[0].Id;
        await UpdateAsync(home, seoTitle: "Patitas | Veterinaria", seoDescription: "Cuidamos a tu mascota en Lima.",
            keywords: "veterinaria", ogImage: "/media/og-home.png");
        await PublishAsync(site.Id);

        var html = (await GetAsync("metadatos.buildy.test", "/")).Html;
        Assert.Contains("<title>Patitas | Veterinaria</title>", html);
        Assert.Contains("<meta name=\"description\" content=\"Cuidamos a tu mascota en Lima.\">", html);
        Assert.Contains("<meta name=\"robots\" content=\"index, follow\">", html);
        Assert.Contains("<link rel=\"canonical\" href=\"https://metadatos.buildy.test/\">", html);
        Assert.Contains("<meta property=\"og:image\" content=\"https://metadatos.buildy.test/media/og-home.png\">", html);
        Assert.Contains("<meta property=\"og:site_name\" content=\"metadatos\">", html);
        Assert.Contains("<meta name=\"twitter:card\" content=\"summary_large_image\">", html);

        // SEO edits are part of the snapshot: they wait for the next publish.
        await UpdateAsync(home, seoTitle: "Nuevo título", noIndex: true);
        Assert.Contains("<title>Patitas | Veterinaria</title>", (await GetAsync("metadatos.buildy.test", "/")).Html);
        await PublishAsync(site.Id);
        var republished = (await GetAsync("metadatos.buildy.test", "/")).Html;
        Assert.Contains("<title>Nuevo título</title>", republished);
        Assert.Contains("<meta name=\"robots\" content=\"noindex, nofollow\">", republished);
    }

    [Fact]
    public async Task Sitemap_lists_indexable_pages_on_the_primary_host_and_robots_points_to_it()
    {
        var site = await CreateSiteAsync("mapa");
        var services = await AddPageAsync(site.Id, "Servicios");
        var hidden = await AddPageAsync(site.Id, "Gracias");
        await UpdateAsync(hidden.Id, noIndex: true);
        await PublishAsync(site.Id);

        var sitemap = await GetAsync("mapa.buildy.test", "/sitemap.xml");
        Assert.Equal(200, sitemap.StatusCode);
        Assert.StartsWith("application/xml", sitemap.ContentType);
        Assert.Contains("<loc>https://mapa.buildy.test/</loc>", sitemap.Html);
        Assert.Contains($"<loc>https://mapa.buildy.test/{services.Slug}</loc>", sitemap.Html);
        Assert.DoesNotContain(hidden.Slug, sitemap.Html);

        var robots = await GetAsync("mapa.buildy.test", "/robots.txt");
        Assert.StartsWith("text/plain", robots.ContentType);
        Assert.Contains("Sitemap: https://mapa.buildy.test/sitemap.xml", robots.Html);

        // With a verified custom domain, canonical URLs move to it (also when served by the subdomain).
        await using (var ctx = Db())
        {
            var website = await ctx.Websites.SingleAsync(w => w.Id == site.Id);
            website.ConnectCustomDomain("www.mapa.pe", "token", DateTimeOffset.UtcNow);
            website.MarkCustomDomainVerified(DateTimeOffset.UtcNow);
            await ctx.SaveChangesAsync();
        }

        Assert.Contains("<loc>https://www.mapa.pe/</loc>", (await GetAsync("mapa.buildy.test", "/sitemap.xml")).Html);
        Assert.Contains("<link rel=\"canonical\" href=\"https://www.mapa.pe/\">", (await GetAsync("www.mapa.pe", "/")).Html);
        Assert.Equal(404, (await GetAsync("desconocido.test", "/sitemap.xml")).StatusCode);
    }

    [Fact]
    public async Task A_site_marked_noindex_disallows_everything()
    {
        var site = await CreateSiteAsync("privado");
        await using (var ctx = Db())
        {
            var result = await new UpdateWebsiteHandler(new TestCurrentTenant(_tenant), new SitesRepository(ctx), new NullAuditLogger())
                .Handle(new UpdateWebsiteCommand(site.Id, null, null, null, """{"noIndex":true}""", null, null), CancellationToken.None);
            Assert.True(result.IsSuccess);
        }

        await PublishAsync(site.Id);

        Assert.Equal("User-agent: *\nDisallow: /\n", (await GetAsync("privado.buildy.test", "/robots.txt")).Html);
        Assert.DoesNotContain("<url>", (await GetAsync("privado.buildy.test", "/sitemap.xml")).Html);
        Assert.Contains("noindex, nofollow", (await GetAsync("privado.buildy.test", "/")).Html);
    }

    // ---- helpers ------------------------------------------------------------------------

    public SitesSeoTests()
    {
    }

    private SitesSeoTests(string db, Guid tenant)
    {
        _db = db;
        _tenant = tenant;
    }

    private SitesTestDbContext Db() =>
        new(new DbContextOptionsBuilder<SitesTestDbContext>().UseInMemoryDatabase(_db).Options, new TestCurrentTenant(_tenant));

    private async Task<WebsiteDto> CreateSiteAsync(string slug)
    {
        await using var ctx = Db();
        var result = await new CreateWebsiteHandler(new TestCurrentTenant(_tenant), new SitesRepository(ctx), new UnlimitedPlan(), new NullAuditLogger())
            .Handle(new CreateWebsiteCommand(slug, slug, null, null), CancellationToken.None);
        Assert.True(result.IsSuccess, result.Error?.Description);
        return result.Value!;
    }

    private async Task<PageDto> AddPageAsync(Guid websiteId, string title)
    {
        await using var ctx = Db();
        var result = await new CreatePageHandler(new TestCurrentTenant(_tenant), new SitesRepository(ctx), new UnlimitedPlan())
            .Handle(new CreatePageCommand(websiteId, title, null, null), CancellationToken.None);
        Assert.True(result.IsSuccess, result.Error?.Description);
        return result.Value!;
    }

    private async Task SaveSectionsAsync(Guid pageId, params SectionInput[] sections)
    {
        await using var ctx = Db();
        var result = await new SavePageSectionsHandler(new TestCurrentTenant(_tenant), new SitesRepository(ctx), new NoPlanLimits())
            .Handle(new SavePageSectionsCommand(pageId, sections, null), CancellationToken.None);
        Assert.True(result.IsSuccess, result.Error?.Description);
    }

    private async Task<Result<PageDto>> UpdateAsync(
        Guid pageId,
        string? title = null,
        string? slug = null,
        string? seoTitle = null,
        string? seoDescription = null,
        string? keywords = null,
        bool? noIndex = null,
        string? ogImage = null)
    {
        await using var ctx = Db();
        return await new UpdatePageHandler(new TestCurrentTenant(_tenant), new SitesRepository(ctx), new NullAuditLogger())
            .Handle(new UpdatePageCommand(pageId, title, slug, null, seoTitle, seoDescription, keywords, noIndex, ogImage), CancellationToken.None);
    }

    private async Task PublishAsync(Guid websiteId)
    {
        await using var ctx = Db();
        var result = await new PublishWebsiteHandler(new TestCurrentTenant(_tenant), new SitesRepository(ctx), Options, new NullAuditLogger())
            .Handle(new PublishWebsiteCommand(websiteId), CancellationToken.None);
        Assert.True(result.IsSuccess, result.Error?.Description);
    }

    private async Task<PublicPageResult> GetAsync(string host, string path)
    {
        await using var ctx = new SitesTestDbContext(
            new DbContextOptionsBuilder<SitesTestDbContext>().UseInMemoryDatabase(_db).Options, new TestCurrentTenant(null));
        return await new GetPublicPageHandler(new SitesRepository(ctx), Options)
            .Handle(new GetPublicPageQuery(host, path), CancellationToken.None);
    }

    private sealed class NullAuditLogger : IAuditLogger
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
