using System.Text.Json;
using Buildy.BuildingBlocks.Application.Caching;
using Buildy.BuildingBlocks.Application.Contracts;
using Buildy.BuildingBlocks.Domain.Security;
using Buildy.BuildingBlocks.SharedKernel.Domain;
using Buildy.Modules.Sites.Application.Abstractions;
using Buildy.Modules.Sites.Application.Contracts;
using Buildy.Modules.Sites.Application.Options;
using Buildy.Modules.Sites.Application.Publishing;
using Buildy.Modules.Sites.Application.UseCases.Domains;
using Buildy.Modules.Sites.Application.UseCases.Pages;
using Buildy.Modules.Sites.Application.UseCases.PublicSite;
using Buildy.Modules.Sites.Application.UseCases.Websites;
using Buildy.Modules.Sites.Domain.Constants;
using Buildy.Modules.Sites.Domain.Errors;
using Buildy.Modules.Sites.Domain.ValueObjects;
using Buildy.Modules.Sites.Infrastructure.Persistence;
using Buildy.TestingSupport.MultiTenancy;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Buildy.Modules.Sites.Persistence.Tests;

/// <summary>
/// Tarea 11: publishing snapshots, public rendering by host (free subdomain and custom domain),
/// HTML escaping, custom domain lifecycle with quotas/audit, and cache invalidation.
/// </summary>
public sealed class SitesPublishingTests
{
    private static readonly SitesOptions Options = new() { BaseDomain = "buildy.test", CustomDomainTarget = "edge.buildy.test" };

    private readonly string _db = Guid.NewGuid().ToString();
    private readonly Guid _tenant = Guid.NewGuid();
    private readonly FakeCache _cache = new();
    private readonly RecordingAuditLogger _audit = new();
    private readonly PlanLimits _limits = new();
    private readonly FakeVerifier _verifier = new();

    // ---- publishing and public rendering -------------------------------------------------

    [Fact]
    public async Task Published_site_is_served_by_its_subdomain_and_later_edits_wait_for_republish()
    {
        var site = await CreateSiteAsync("mi-negocio");
        await SaveHomeAsync(site, """{"headline":"Bienvenidos","ctaText":"Contáctanos","ctaHref":"#contacto"}""");

        Assert.Equal(404, (await GetPageAsync("mi-negocio.buildy.test", "/")).StatusCode); // draft: not public

        var published = await PublishAsync(site.Id);
        Assert.True(published.IsSuccess, published.Error?.Description);
        Assert.Equal("https://mi-negocio.buildy.test", published.Value!.PublishedUrl);

        var page = await GetPageAsync("Mi-Negocio.buildy.test:443", "/");
        Assert.Equal(200, page.StatusCode);
        Assert.Contains("<h1>Bienvenidos</h1>", page.Html);
        Assert.Contains("href=\"#contacto\"", page.Html);
        Assert.Contains("<link rel=\"canonical\" href=\"https://mi-negocio.buildy.test/\">", page.Html);

        await SaveHomeAsync(site, """{"headline":"Texto en borrador"}""");
        var stillOld = await GetPageAsync("mi-negocio.buildy.test", "/");
        Assert.Contains("Bienvenidos", stillOld.Html);
        Assert.DoesNotContain("borrador", stillOld.Html);

        await PublishAsync(site.Id); // invalidates the cached snapshot
        Assert.Contains("Texto en borrador", (await GetPageAsync("mi-negocio.buildy.test", "/")).Html);
    }

    [Fact]
    public async Task Pages_are_served_by_path_hidden_sections_are_skipped_and_unknown_paths_return_404()
    {
        var site = await CreateSiteAsync("clinica-vet");
        await SaveHomeAsync(site, """{"headline":"Inicio"}""");
        await using (var ctx = Db())
        {
            var created = await new CreatePageHandler(new TestCurrentTenant(_tenant), new SitesRepository(ctx), _limits)
                .Handle(new CreatePageCommand(site.Id, "Servicios", "servicios", null), CancellationToken.None);
            Assert.True(created.IsSuccess, created.Error?.Description);
            var saved = await new SavePageSectionsHandler(new TestCurrentTenant(_tenant), new SitesRepository(ctx), new NoPlanLimits())
                .Handle(new SavePageSectionsCommand(created.Value!.Id,
                [
                    new SectionInput(SectionTypes.Services, null, """{"title":"Nuestros servicios","items":[{"title":"Vacunas","description":"Para perros y gatos"}]}""", null),
                    new SectionInput(SectionTypes.Text, null, """{"body":"Sección oculta"}""", null, IsVisible: false)
                ], null), CancellationToken.None);
            Assert.True(saved.IsSuccess, saved.Error?.Description);
        }

        await PublishAsync(site.Id);

        var services = await GetPageAsync("clinica-vet.buildy.test", "/servicios/");
        Assert.Equal(200, services.StatusCode);
        Assert.Contains("<h3>Vacunas</h3>", services.Html);
        Assert.DoesNotContain("Sección oculta", services.Html);
        Assert.Contains("aria-current=\"page\">Servicios</a>", services.Html);

        var missing = await GetPageAsync("clinica-vet.buildy.test", "/no-existe");
        Assert.Equal(404, missing.StatusCode);
        Assert.Equal(site.Id, missing.WebsiteId);
        Assert.Contains("Página no encontrada", missing.Html);
    }

    [Fact]
    public async Task Unknown_hosts_unpublished_sites_and_the_platform_domain_return_404()
    {
        var site = await CreateSiteAsync("se-despublica");
        await SaveHomeAsync(site, """{"headline":"Hola"}""");
        await PublishAsync(site.Id);
        Assert.Equal(200, (await GetPageAsync("se-despublica.buildy.test", "/")).StatusCode);

        await using (var ctx = Db())
        {
            var result = await new UnpublishWebsiteHandler(new TestCurrentTenant(_tenant), new SitesRepository(ctx), _audit, _cache)
                .Handle(new UnpublishWebsiteCommand(site.Id), CancellationToken.None);
            Assert.True(result.IsSuccess);
        }

        Assert.Equal(404, (await GetPageAsync("se-despublica.buildy.test", "/")).StatusCode);
        Assert.Equal(404, (await GetPageAsync("no-existe.buildy.test", "/")).StatusCode);
        Assert.Equal(404, (await GetPageAsync("buildy.test", "/")).StatusCode);
        Assert.Equal(404, (await GetPageAsync("a.b.se-despublica.buildy.test", "/")).StatusCode);
        Assert.Equal(404, (await GetPageAsync(null, "/")).StatusCode);
    }

    [Fact]
    public async Task Changing_the_slug_moves_the_public_url_and_the_old_host_stops_resolving()
    {
        var site = await CreateSiteAsync("nombre-viejo");
        await SaveHomeAsync(site, """{"headline":"Hola"}""");
        await PublishAsync(site.Id);
        Assert.Equal(200, (await GetPageAsync("nombre-viejo.buildy.test", "/")).StatusCode); // cached host

        await using (var ctx = Db())
        {
            var updated = await new UpdateWebsiteHandler(new TestCurrentTenant(_tenant), new SitesRepository(ctx), _audit, _cache)
                .Handle(new UpdateWebsiteCommand(site.Id, null, "nombre-nuevo", null, null, null, null), CancellationToken.None);
            Assert.True(updated.IsSuccess, updated.Error?.Description);
            Assert.Equal("https://nombre-nuevo.buildy.test", updated.Value!.PublishedUrl);
        }

        Assert.Equal(404, (await GetPageAsync("nombre-viejo.buildy.test", "/")).StatusCode);
        Assert.Equal(200, (await GetPageAsync("nombre-nuevo.buildy.test", "/")).StatusCode);
    }

    [Fact]
    public void Renderer_encodes_text_and_drops_unsafe_urls_colors_and_styles()
    {
        // Content is sanitized when saved; the renderer must still be safe on its own.
        var props = JsonDocument.Parse("""
            {"headline":"<script>alert(1)</script>","subheadline":"\"><img src=x onerror=alert(1)>",
             "ctaText":"Ir","ctaHref":"javascript:alert(1)","secondaryCtaText":"Otro","secondaryCtaHref":"//evil.example",
             "accentColor":"red;background:url(x)","badge":"</style><script>x</script>"}
            """).RootElement;
        var styles = JsonDocument.Parse("""{"backgroundColor":"#fff\" onload=\"x","padding":"1rem;position:fixed","textAlign":"center"}""").RootElement;
        var gallery = JsonDocument.Parse("""{"items":[{"imageUrl":"data:text/html,<script>","caption":"a"},{"imageUrl":"http://insecure.example/x.png"},{"imageUrl":"https://cdn.example/ok.png","caption":"<b>ok</b>"}]}""").RootElement;
        var empty = JsonDocument.Parse("{}").RootElement;
        var whatsapp = JsonDocument.Parse("""{"isActive":true,"phoneNumber":"+51 999 888 777","defaultMessage":"Hola & <adiós>"}""").RootElement;

        var page = new PublishedPage(Guid.NewGuid(), string.Empty, "Inicio", true, new PublishedPageSeo("<Título>", null, null, true),
        [
            new PublishedSection(Guid.NewGuid(), SectionTypes.Hero, props, styles),
            new PublishedSection(Guid.NewGuid(), SectionTypes.Gallery, gallery, empty)
        ]);
        var site = new PublishedSiteSnapshot(1, Guid.NewGuid(), "Sitio <b>", null, empty, empty, whatsapp, [page], DateTimeOffset.UtcNow);

        var html = PublishedSiteRenderer.RenderPage(site, page, "demo.buildy.test");

        Assert.DoesNotContain("<script", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("<img src=x", html);
        Assert.DoesNotContain("javascript:", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("//evil.example", html);
        Assert.DoesNotContain("onload", html);
        Assert.DoesNotContain("1rem;position", html);
        Assert.DoesNotContain("data:text/html", html);
        Assert.DoesNotContain("http://insecure.example", html);
        Assert.DoesNotContain("red;background", html);
        Assert.Contains("&lt;script&gt;alert(1)&lt;/script&gt;", html);
        Assert.Contains("<title>&lt;Título&gt;</title>", html);
        Assert.Contains("style=\"text-align:center\"", html);
        Assert.Contains("src=\"https://cdn.example/ok.png\"", html);
        Assert.Contains("name=\"robots\" content=\"noindex, nofollow\"", html);
        Assert.Contains("href=\"https://wa.me/51999888777?text=Hola%20%26%20%3Cadi%C3%B3s%3E\"", html);
    }

    [Theory]
    [InlineData("#seccion", "#seccion")]
    [InlineData("/contacto", "/contacto")]
    [InlineData("contacto", "/contacto")]
    [InlineData("https://example.com/a?b=1", "https://example.com/a?b=1")]
    [InlineData("mailto:hola@example.com", "mailto:hola@example.com")]
    [InlineData("tel:+51999", "tel:+51999")]
    [InlineData("javascript:alert(1)", null)]
    [InlineData(" java\tscript:alert(1)", null)]
    [InlineData("data:text/html,x", null)]
    [InlineData("//evil.example", null)]
    [InlineData("vbscript:x", null)]
    public void Safe_url_allows_only_known_schemes(string input, string? expected) =>
        Assert.Equal(expected, PublishedSiteRenderer.SafeUrl(input));

    // ---- custom domains -------------------------------------------------------------------

    [Theory]
    [InlineData("WWW.MiNegocio.pe", "www.minegocio.pe")]
    [InlineData("https://minegocio.com/contacto?x=1", "minegocio.com")]
    [InlineData("minegocio.com.", "minegocio.com")]
    [InlineData("panadería.pe", "xn--panadera-i2a.pe")]
    public void Custom_domains_are_normalized(string input, string expected)
    {
        Assert.True(HostNames.TryNormalizeCustomDomain(input, "buildy.test", out var domain));
        Assert.Equal(expected, domain);
    }

    [Theory]
    [InlineData("")]
    [InlineData("localhost")]
    [InlineData("192.168.0.1")]
    [InlineData("[::1]")]
    [InlineData("buildy.test")]
    [InlineData("tienda.buildy.test")]
    [InlineData("user@minegocio.com")]
    [InlineData("-malo-.com")]
    [InlineData("mi negocio.com")]
    [InlineData("minegocio.c")]
    public void Invalid_or_platform_domains_are_rejected(string input) =>
        Assert.False(HostNames.TryNormalizeCustomDomain(input, "buildy.test", out _));

    [Fact]
    public async Task Custom_domain_lifecycle_connect_verify_serve_and_disconnect()
    {
        var site = await CreateSiteAsync("dominio-propio");
        await SaveHomeAsync(site, """{"headline":"En mi dominio"}""");
        await PublishAsync(site.Id);

        var connected = await ConnectAsync(site.Id, "https://WWW.MiNegocio.pe/");
        Assert.True(connected.IsSuccess, connected.Error?.Description);
        var dto = connected.Value!;
        Assert.Equal("www.minegocio.pe", dto.CustomDomain);
        Assert.Equal("pending", dto.Status);
        Assert.Equal("none", dto.SslStatus);
        Assert.Equal(new DnsRecordDto("TXT", "_buildy-verify.www.minegocio.pe", dto.VerificationRecord.Value), dto.VerificationRecord);
        Assert.StartsWith("buildy-", dto.VerificationRecord.Value);
        Assert.Equal(new DnsRecordDto("CNAME", "www.minegocio.pe", "edge.buildy.test"), dto.RoutingRecord);
        Assert.Contains((PlanLimit.CustomDomains, 1), _limits.Registered);
        Assert.Contains(_audit.Entries, e => e.Action == AuditActions.DomainConnected);

        // Retrying the same domain is idempotent; another domain needs a disconnect first.
        Assert.Equal(dto.VerificationRecord.Value, (await ConnectAsync(site.Id, "www.minegocio.pe")).Value!.VerificationRecord.Value);
        Assert.Equal(SiteErrors.WebsiteAlreadyHasCustomDomain, (await ConnectAsync(site.Id, "otro.pe")).Error);

        // Not verified yet: the domain does not serve the site.
        Assert.Equal(404, (await GetPageAsync("www.minegocio.pe", "/")).StatusCode);

        var failed = await VerifyAsync(site.Id);
        Assert.Equal("failed", failed.Value!.Status);
        Assert.Equal(("_buildy-verify.www.minegocio.pe", dto.VerificationRecord.Value), _verifier.LastQuery);
        Assert.Equal(404, (await GetPageAsync("www.minegocio.pe", "/")).StatusCode);

        _verifier.Result = true;
        var verified = await VerifyAsync(site.Id);
        Assert.Equal("verified", verified.Value!.Status);
        Assert.Equal("pending", verified.Value.SslStatus);
        Assert.NotNull(verified.Value.VerifiedAt);
        Assert.Contains(_audit.Entries, e => e.Action == AuditActions.DomainVerified);

        var served = await GetPageAsync("WWW.minegocio.pe", "/");
        Assert.Equal(200, served.StatusCode);
        Assert.Contains("En mi dominio", served.Html);
        Assert.Contains("href=\"https://www.minegocio.pe/\"", served.Html);
        Assert.Equal(200, (await GetPageAsync("dominio-propio.buildy.test", "/")).StatusCode); // subdomain keeps working

        await using (var ctx = Db())
        {
            var disconnected = await new DisconnectCustomDomainHandler(new TestCurrentTenant(_tenant), new SitesRepository(ctx), _limits, _audit, _cache)
                .Handle(new DisconnectCustomDomainCommand(site.Id), CancellationToken.None);
            Assert.True(disconnected.IsSuccess);
        }

        Assert.Contains((PlanLimit.CustomDomains, -1), _limits.Registered);
        Assert.Equal(404, (await GetPageAsync("www.minegocio.pe", "/")).StatusCode);
        Assert.Equal(SiteErrors.CustomDomainNotConnected, (await VerifyAsync(site.Id)).Error);
    }

    [Fact]
    public async Task A_domain_can_belong_to_only_one_website_across_tenants()
    {
        var site = await CreateSiteAsync("primero");
        Assert.True((await ConnectAsync(site.Id, "compartido.com")).IsSuccess);

        var other = new SitesPublishingTestsTenant(_db, Guid.NewGuid());
        var otherSite = await other.Tests.CreateSiteAsync("segundo");
        Assert.Equal(SiteErrors.CustomDomainAlreadyInUse, (await other.Tests.ConnectAsync(otherSite.Id, "Compartido.com")).Error);

        // ...and a tenant cannot manage another tenant's website domain.
        Assert.Equal(SiteErrors.WebsiteNotFound, (await other.Tests.ConnectAsync(site.Id, "libre.com")).Error);
    }

    [Fact]
    public async Task Connecting_rejects_invalid_domains_and_respects_the_plan_limit()
    {
        var site = await CreateSiteAsync("con-limite");
        Assert.Equal(SiteErrors.InvalidCustomDomain, (await ConnectAsync(site.Id, "tienda.buildy.test")).Error);

        _limits.Allow = false;
        var denied = await ConnectAsync(site.Id, "minegocio.com");
        Assert.Equal("Sites.PlanLimitExceeded", denied.Error!.Code);
        Assert.DoesNotContain(_limits.Registered, r => r.Limit == PlanLimit.CustomDomains);

        await using var ctx = Db();
        Assert.Null((await ctx.Websites.SingleAsync(w => w.Id == site.Id)).CustomDomain);
    }

    [Fact]
    public async Task Deleting_a_website_releases_its_custom_domain_quota()
    {
        var site = await CreateSiteAsync("se-borra");
        Assert.True((await ConnectAsync(site.Id, "borrable.com")).IsSuccess);

        await using (var ctx = Db())
        {
            var deleted = await new DeleteWebsiteHandler(new TestCurrentTenant(_tenant), new SitesRepository(ctx), _limits, _audit, _cache)
                .Handle(new DeleteWebsiteCommand(site.Id), CancellationToken.None);
            Assert.True(deleted.IsSuccess);
        }

        Assert.Contains((PlanLimit.CustomDomains, -1), _limits.Registered);
    }

    // ---- helpers --------------------------------------------------------------------------

    private SitesTestDbContext Db() =>
        new(new DbContextOptionsBuilder<SitesTestDbContext>().UseInMemoryDatabase(_db).Options, new TestCurrentTenant(_tenant));

    internal async Task<WebsiteDto> CreateSiteAsync(string slug)
    {
        await using var ctx = Db();
        var result = await new CreateWebsiteHandler(new TestCurrentTenant(_tenant), new SitesRepository(ctx), _limits, _audit)
            .Handle(new CreateWebsiteCommand(slug, slug, null, null), CancellationToken.None);
        Assert.True(result.IsSuccess, result.Error?.Description);
        return result.Value!;
    }

    private async Task SaveHomeAsync(WebsiteDto site, string heroProps)
    {
        await using var ctx = Db();
        var saved = await new SavePageSectionsHandler(new TestCurrentTenant(_tenant), new SitesRepository(ctx), new NoPlanLimits())
            .Handle(new SavePageSectionsCommand(site.Pages[0].Id, [new SectionInput(SectionTypes.Hero, "Portada", heroProps, null)], null), CancellationToken.None);
        Assert.True(saved.IsSuccess, saved.Error?.Description);
    }

    private async Task<Result<WebsiteDto>> PublishAsync(Guid websiteId)
    {
        await using var ctx = Db();
        return await new PublishWebsiteHandler(new TestCurrentTenant(_tenant), new SitesRepository(ctx), Options, _audit, _cache)
            .Handle(new PublishWebsiteCommand(websiteId), CancellationToken.None);
    }

    internal async Task<Result<DomainVerificationResultDto>> ConnectAsync(Guid websiteId, string domain)
    {
        await using var ctx = Db();
        return await new ConnectCustomDomainHandler(new TestCurrentTenant(_tenant), new SitesRepository(ctx), _limits, Options, _audit, _cache)
            .Handle(new ConnectCustomDomainCommand(websiteId, domain), CancellationToken.None);
    }

    private async Task<Result<DomainVerificationResultDto>> VerifyAsync(Guid websiteId)
    {
        await using var ctx = Db();
        return await new VerifyCustomDomainHandler(new TestCurrentTenant(_tenant), new SitesRepository(ctx), _verifier, Options, _audit, _cache)
            .Handle(new VerifyCustomDomainCommand(websiteId), CancellationToken.None);
    }

    [Fact]
    public async Task A_suspended_tenant_site_answers_404_on_every_path_and_returns_when_reactivated()
    {
        var site = await CreateSiteAsync("en-suspension");
        await SaveHomeAsync(site, """{"headline":"Abierto"}""");
        Assert.True((await PublishAsync(site.Id)).IsSuccess);
        Assert.Equal(200, (await GetPageAsync("en-suspension.buildy.test", "/")).StatusCode); // cached snapshot

        _status.Suspended.Add(_tenant); // SA-03: the cached snapshot must not keep it online
        foreach (var path in new[] { "/", "/sitemap.xml", "/robots.txt" })
        {
            var page = await GetPageAsync("en-suspension.buildy.test", path);
            Assert.Equal(404, page.StatusCode);
            Assert.DoesNotContain("Abierto", page.Html);
        }

        _status.Suspended.Remove(_tenant);
        Assert.Contains("Abierto", (await GetPageAsync("en-suspension.buildy.test", "/")).Html);
    }

    private readonly SitesT10EngagementTests.FakeTenantStatus _status = new();

    /// <summary>Anonymous request: no tenant resolved, as on the public site.</summary>
    private async Task<PublicPageResult> GetPageAsync(string? host, string path)
    {
        await using var ctx = new SitesTestDbContext(
            new DbContextOptionsBuilder<SitesTestDbContext>().UseInMemoryDatabase(_db).Options, new TestCurrentTenant(null));
        return await new GetPublicPageHandler(new SitesRepository(ctx), Options, _cache, _status)
            .Handle(new GetPublicPageQuery(host, path), CancellationToken.None);
    }

    /// <summary>Same database, another tenant.</summary>
    private sealed class SitesPublishingTestsTenant(string db, Guid tenant)
    {
        public SitesPublishingTests Tests { get; } = new(db, tenant);
    }

    private SitesPublishingTests(string db, Guid tenant)
    {
        _db = db;
        _tenant = tenant;
    }

    public SitesPublishingTests()
    {
    }

    private sealed class FakeVerifier : IDomainVerifier
    {
        public bool Result { get; set; }
        public (string Name, string Value)? LastQuery { get; private set; }

        public Task<bool> HasTxtRecordAsync(string recordName, string expectedValue, CancellationToken ct = default)
        {
            LastQuery = (recordName, expectedValue);
            return Task.FromResult(Result);
        }
    }

    /// <summary>In-memory cache with tags, so stale entries show up if a handler forgets to invalidate.</summary>
    private sealed class FakeCache : ICacheService
    {
        private readonly Dictionary<string, (object Value, string[] Tags)> _entries = [];

        public async Task<T> GetOrCreateAsync<T>(string key, Func<CancellationToken, ValueTask<T>> factory, CacheOptions? options = null, IEnumerable<string>? tags = null, CancellationToken ct = default)
        {
            if (_entries.TryGetValue(key, out var hit))
            {
                return (T)hit.Value;
            }

            var value = await factory(ct);
            _entries[key] = (value!, tags?.ToArray() ?? []);
            return value;
        }

        public Task RemoveAsync(string key, CancellationToken ct = default)
        {
            _entries.Remove(key);
            return Task.CompletedTask;
        }

        public Task RemoveByTagAsync(string tag, CancellationToken ct = default)
        {
            foreach (var key in _entries.Where(e => e.Value.Tags.Contains(tag)).Select(e => e.Key).ToList())
            {
                _entries.Remove(key);
            }

            return Task.CompletedTask;
        }
    }

    private sealed class RecordingAuditLogger : IAuditLogger
    {
        public List<AuditEntry> Entries { get; } = [];

        public Task LogAsync(AuditEntry entry, CancellationToken ct)
        {
            Entries.Add(entry);
            return Task.CompletedTask;
        }
    }

    private sealed class PlanLimits : IPlanLimitService
    {
        public bool Allow { get; set; } = true;
        public List<(PlanLimit Limit, int Amount)> Registered { get; } = [];

        public Task<PlanCheckResult> CheckAsync(PlanLimit limit, int requested = 1, CancellationToken ct = default) =>
            Task.FromResult(new PlanCheckResult(Allow, limit, 0, Allow ? int.MaxValue : 0, Allow ? null : "Tu plan no incluye dominios propios."));

        public Task<PlanCheckResult> CheckScopedAsync(PlanLimit limit, string scopeKey, int requested = 1, CancellationToken ct = default) =>
            Task.FromResult(new PlanCheckResult(true, limit, 0, int.MaxValue, null));

        public Task RegisterUsageAsync(PlanLimit limit, int amount, CancellationToken ct = default)
        {
            Registered.Add((limit, amount));
            return Task.CompletedTask;
        }

        public Task RegisterScopedUsageAsync(PlanLimit limit, string scopeKey, int amount, CancellationToken ct = default) =>
            Task.CompletedTask;
    }
}
