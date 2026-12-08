using System.Text.Json;
using Buildy.BuildingBlocks.Application.Contracts;
using Buildy.BuildingBlocks.Application.Events;
using Buildy.BuildingBlocks.Domain.MultiTenancy;
using Buildy.BuildingBlocks.Domain.Security;
using Buildy.BuildingBlocks.Infrastructure.Events;
using Buildy.Modules.Sites.Application.Content;
using Buildy.Modules.Sites.Application.Contracts;
using Buildy.Modules.Sites.Application.Options;
using Buildy.Modules.Sites.Application.Publishing;
using Buildy.Modules.Sites.Application.UseCases.Pages;
using Buildy.Modules.Sites.Application.UseCases.PublicSite;
using Buildy.Modules.Sites.Application.UseCases.Websites;
using Buildy.Modules.Sites.Domain.Constants;
using Buildy.Modules.Sites.Infrastructure.Persistence;
using Buildy.TestingSupport.MultiTenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Buildy.Modules.Sites.Persistence.Tests;

/// <summary>
/// Tarea 15B: user content is sanitized on the server and encoded in the published render,
/// public requests are bounded and uploads are checked by content.
/// </summary>
public sealed class SitesSecurityTests
{
    private static readonly SitesOptions Options = new() { BaseDomain = "buildy.test" };

    /// <summary>Known XSS vectors for text, attributes and URLs.</summary>
    private static readonly string[] XssVectors =
    [
        "<script>alert(1)</script>",
        "\"><img src=x onerror=alert(1)>",
        "'><svg onload=alert(1)>",
        "javascript:alert(1)",
        " JaVa\tScRiPt:alert(1)",
        "data:text/html;base64,PHNjcmlwdD5hbGVydCgxKTwvc2NyaXB0Pg==",
        "vbscript:msgbox(1)",
        "</title><script>alert(1)</script>",
        "<iframe src=//evil.example></iframe>"
    ];

    private readonly string _db = Guid.NewGuid().ToString();
    private readonly Guid _tenant = Guid.NewGuid();

    // ---- server-side sanitization ----------------------------------------------------------

    [Theory]
    [InlineData("javascript:alert(1)", "")]
    [InlineData(" java\tscript:alert(1)", "")]
    [InlineData("data:image/svg+xml;base64,AAAA", "")]
    [InlineData("//evil.example/x", "")]
    [InlineData("/\\evil.example", "")]
    [InlineData("file:///etc/passwd", "")]
    [InlineData("https://patitas.pe/contacto", "https://patitas.pe/contacto")]
    [InlineData("#contacto", "#contacto")]
    [InlineData("/servicios", "/servicios")]
    [InlineData("mailto:hola@patitas.pe", "mailto:hola@patitas.pe")]
    public void Url_fields_only_keep_allowed_urls(string href, string expected)
    {
        var props = JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["ctaHref"] = href,
            ["imageUrl"] = href,
            ["items"] = new[] { new Dictionary<string, string> { ["link"] = href } }
        });

        Assert.True(SectionContentSanitizer.TrySanitizeProps(props, out var clean));
        using var doc = JsonDocument.Parse(clean);
        Assert.Equal(expected, doc.RootElement.GetProperty("ctaHref").GetString());
        Assert.Equal(expected, doc.RootElement.GetProperty("imageUrl").GetString());
        Assert.Equal(expected, doc.RootElement.GetProperty("items")[0].GetProperty("link").GetString());
    }

    [Fact]
    public void Text_fields_lose_markup_and_script_urls()
    {
        var props = JsonSerializer.Serialize(new Dictionary<string, string>
        {
            ["headline"] = "<b>Hola</b><script>alert(1)</script> mundo",
            ["body"] = "javascript:alert(1)",
            ["caption"] = "\"><img src=x onerror=alert(1)>"
        });

        Assert.True(SectionContentSanitizer.TrySanitizeProps(props, out var clean));
        using var doc = JsonDocument.Parse(clean);
        Assert.Equal("Hola mundo", doc.RootElement.GetProperty("headline").GetString());
        Assert.Equal(string.Empty, doc.RootElement.GetProperty("body").GetString());
        Assert.DoesNotContain("<img", doc.RootElement.GetProperty("caption").GetString());
    }

    [Fact]
    public async Task Website_settings_seo_and_names_are_sanitized()
    {
        var site = await CreateSiteAsync("clinica");
        var seo = """{"defaultTitle":"<script>alert(1)</script>Patitas","ogImage":"javascript:alert(1)","keywords":["<b>vet</b>"]}""";
        var styles = """{"primary":"#059669","background":"url(https://evil.example/x)"}""";

        await using (var ctx = Db())
        {
            var updated = await new UpdateWebsiteHandler(Tenant(), new SitesRepository(ctx), new NullAudit())
                .Handle(new UpdateWebsiteCommand(site.Id, "<i>Patitas</i>", null, "<script>x</script>Vet", seo, null, styles), CancellationToken.None);
            Assert.True(updated.IsSuccess, updated.Error?.Description);
            var dto = updated.Value!;
            Assert.Equal("Patitas", dto.Name);
            Assert.Equal("Vet", dto.Description);

            using var seoDoc = JsonDocument.Parse(dto.SeoJson);
            Assert.Equal("Patitas", seoDoc.RootElement.GetProperty("defaultTitle").GetString());
            Assert.Equal(string.Empty, seoDoc.RootElement.GetProperty("ogImage").GetString());
            Assert.Equal("vet", seoDoc.RootElement.GetProperty("keywords")[0].GetString());

            using var stylesDoc = JsonDocument.Parse(dto.GlobalStylesJson);
            Assert.False(stylesDoc.RootElement.TryGetProperty("background", out _));
        }

        await using (var ctx = Db())
        {
            var invalid = await new UpdateWebsiteHandler(Tenant(), new SitesRepository(ctx), new NullAudit())
                .Handle(new UpdateWebsiteCommand(site.Id, null, null, null, "[1,2]", null, null), CancellationToken.None);
            Assert.Equal("Sites.Validation", invalid.Error?.Code);
        }
    }

    [Fact]
    public async Task Page_titles_and_seo_text_are_sanitized()
    {
        var site = await CreateSiteAsync("clinica");
        await using var ctx = Db();
        var created = await new CreatePageHandler(Tenant(), new SitesRepository(ctx), new UnlimitedPlan())
            .Handle(new CreatePageCommand(site.Id, "<b>Servicios</b>", null, "<script>x</script>Todo"), CancellationToken.None);
        Assert.True(created.IsSuccess, created.Error?.Description);
        Assert.Equal("Servicios", created.Value!.Title);
        Assert.Equal("Todo", created.Value.Description);

        await using var ctx2 = Db();
        var updated = await new UpdatePageHandler(Tenant(), new SitesRepository(ctx2), new NullAudit())
            .Handle(new UpdatePageCommand(created.Value.Id, null, null, null, "</title><script>alert(1)</script>Vacunas",
                "<img src=x onerror=alert(1)>Descripción", null, null, null), CancellationToken.None);
        Assert.True(updated.IsSuccess, updated.Error?.Description);
        Assert.Equal("Vacunas", updated.Value!.SeoTitle);
        Assert.Equal("Descripción", updated.Value.SeoDescription);
    }

    // ---- published render (defense in depth: content that skipped the sanitizer) ----------

    [Fact]
    public void The_published_render_encodes_every_known_vector()
    {
        foreach (var vector in XssVectors)
        {
            var props = new Dictionary<string, object?>
            {
                ["badge"] = vector,
                ["headline"] = vector,
                ["subheadline"] = vector,
                ["ctaText"] = vector,
                ["ctaHref"] = vector,
                ["secondaryCtaText"] = "Más",
                ["secondaryCtaHref"] = vector,
                ["accentColor"] = "red;background:url(https://evil.example/x)\" onmouseover=\"alert(1)",
                ["imageUrl"] = vector,
                ["alt"] = vector,
                ["caption"] = vector,
                ["title"] = vector
            };
            var styles = new Dictionary<string, object?>
            {
                ["backgroundColor"] = "#fff\" onclick=\"alert(1)",
                ["padding"] = "1px;background:url(javascript:alert(1))"
            };

            var site = new PublishedSiteSnapshot(
                PublishedSiteSnapshot.CurrentVersion,
                Guid.NewGuid(),
                vector,
                vector,
                Element(new Dictionary<string, object?> { ["primary"] = "red;}</style><script>alert(1)</script>" }),
                Element(new Dictionary<string, object?> { ["ogImage"] = vector, ["defaultDescription"] = vector }),
                Element(new Dictionary<string, object?> { ["isActive"] = true, ["phoneNumber"] = vector, ["buttonText"] = vector }),
                [
                    new PublishedPage(Guid.NewGuid(), string.Empty, vector, true, new PublishedPageSeo(vector, vector, vector, false, vector),
                    [
                        new PublishedSection(Guid.NewGuid(), SectionTypes.Hero, Element(props), Element(styles)),
                        new PublishedSection(Guid.NewGuid(), SectionTypes.Image, Element(props), Element(styles)),
                        new PublishedSection(Guid.NewGuid(), SectionTypes.Cta, Element(props), Element(styles))
                    ])
                ],
                DateTimeOffset.UtcNow);

            var html = PublishedSiteRenderer.RenderPage(site, site.Pages[0], "clinica.buildy.test");

            Assert.DoesNotContain("<script", html, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("<img src=x", html, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("<svg", html, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("<iframe", html, StringComparison.OrdinalIgnoreCase);
            // No event handler attribute inside a real tag (encoded text such as "&lt;img onerror=" is fine).
            Assert.Empty(EventHandlerAttributes(html));
            Assert.DoesNotContain("href=\"javascript", html, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("href=\"data:", html, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("src=\"javascript", html, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("src=\"data:", html, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("url(", html.Replace("url(data:", string.Empty, StringComparison.Ordinal), StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("onsubmit", html, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void The_content_security_policy_forbids_scripts_and_framing_by_others()
    {
        var csp = PublishedSiteRenderer.ContentSecurityPolicy;
        Assert.Contains("default-src 'none'", csp);
        Assert.DoesNotContain("script-src", csp);
        Assert.Contains("base-uri 'none'", csp);
        Assert.Contains("form-action 'self'", csp);
        Assert.Contains("frame-ancestors 'self'", csp);
    }

    // ---- public route --------------------------------------------------------------------

    [Theory]
    [InlineData("clinica.buildy.test<script>", "/")]
    [InlineData("clínica.buildy.test", "/")]
    [InlineData("clinica.buildy.test", null)]
    public async Task Malformed_public_requests_get_404_without_a_lookup(string host, string? path)
    {
        var repository = new CountingRepository();
        var result = await new GetPublicPageHandler(repository, Options)
            .Handle(new GetPublicPageQuery(host, path ?? "/" + new string('a', 2000)), CancellationToken.None);

        Assert.Equal(404, result.StatusCode);
        Assert.Equal(0, repository.Lookups);
    }

    // ---- uploads -------------------------------------------------------------------------

    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0x0D];
    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 0, 0x10, 0x4A, 0x46, 0x49, 0x46, 0, 1];
    private static readonly byte[] Webp = "RIFF\0\0\0\0WEBP"u8.ToArray();
    private static readonly byte[] Svg = "<svg xmlns=\"ht"u8.ToArray();
    private static readonly byte[] Html = "<html><script>"u8.ToArray();

    [Fact]
    public void Uploads_are_checked_by_content_not_by_what_the_client_says()
    {
        var options = new SitesOptions();

        var png = MediaUploadValidator.Validate(options, "logo.png", "image/png", 2048, Png);
        Assert.True(png.IsSuccess, png.Error?.Description);
        Assert.Equal("image/png", png.Value!.ContentType);
        Assert.EndsWith(".png", png.Value.SafeFileName);
        Assert.DoesNotContain("logo", png.Value.SafeFileName);

        Assert.True(MediaUploadValidator.Validate(options, "foto.JPG", "image/jpg", 2048, Jpeg).IsSuccess);
        Assert.True(MediaUploadValidator.Validate(options, "foto.webp", "image/webp", 2048, Webp).IsSuccess);

        Assert.True(MediaUploadValidator.Validate(options, "xss.svg", "image/svg+xml", 2048, Svg).IsFailure);
        Assert.True(MediaUploadValidator.Validate(options, "xss.png", "image/png", 2048, Svg).IsFailure);
        Assert.True(MediaUploadValidator.Validate(options, "page.png", "image/png", 2048, Html).IsFailure);
        Assert.True(MediaUploadValidator.Validate(options, "logo.png", "image/gif", 2048, Png).IsFailure);
        Assert.True(MediaUploadValidator.Validate(options, "logo.html", "image/png", 2048, Png).IsFailure);
        Assert.True(MediaUploadValidator.Validate(options, "logo.png", "image/png", 0, Png).IsFailure);
        Assert.True(MediaUploadValidator.Validate(options, "logo.png", "image/png", options.MaxMediaFileSizeBytes + 1, Png).IsFailure);
        Assert.True(MediaUploadValidator.Validate(new SitesOptions { AllowedMediaMimeTypes = ["image/png"] }, "a.gif", "image/gif", 10, "GIF89a\0\0\0\0\0\0"u8).IsFailure);
    }

    [Fact]
    public void The_original_file_name_is_kept_only_as_plain_text()
    {
        Assert.Equal("logo.png", MediaUploadValidator.SafeDisplayName("..\\..\\windows\\logo.png"));
        Assert.Equal("logo.png", MediaUploadValidator.SafeDisplayName("/etc/../logo.png"));
        Assert.Equal("x.png", MediaUploadValidator.SafeDisplayName("<b>x</b>.png"));
        Assert.Equal(MediaUploadValidator.MaxOriginalNameLength, MediaUploadValidator.SafeDisplayName(new string('a', 500) + ".png").Length);
    }

    // ---- persistence ---------------------------------------------------------------------

    [Fact]
    public void The_context_resolves_with_its_own_options_when_several_contexts_are_registered()
    {
        var services = new ServiceCollection();
        services.AddScoped<ICurrentTenant>(_ => new TestCurrentTenant(Guid.NewGuid()));
        services.AddSingleton<IDomainEventDispatcher>(EmptyDomainEventDispatcher.Instance);
        services.AddDbContext<SitesDbContext>(o => o.UseInMemoryDatabase("sites-" + Guid.NewGuid()));
        services.AddDbContext<OtherDbContext>(o => o.UseInMemoryDatabase("other-" + Guid.NewGuid()));

        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        var sites = scope.ServiceProvider.GetRequiredService<SitesDbContext>();
        Assert.Equal(0, sites.Websites.Count());
    }

    // ---- helpers -------------------------------------------------------------------------

    private static JsonElement Element(object value) => JsonSerializer.SerializeToElement(value);

    /// <summary>
    /// Event handler attributes of real tags: quoted attribute values are removed first, because the
    /// renderer encodes quotes, so text inside a value can never become an attribute.
    /// </summary>
    private static List<string> EventHandlerAttributes(string html) =>
        System.Text.RegularExpressions.Regex.Matches(html, "<[a-zA-Z][^>]*>")
            .Select(tag => System.Text.RegularExpressions.Regex.Replace(tag.Value, "\"[^\"]*\"", "\"\""))
            .Where(tag => System.Text.RegularExpressions.Regex.IsMatch(tag, @"\son[a-z]+\s*=", System.Text.RegularExpressions.RegexOptions.IgnoreCase))
            .ToList();

    private TestCurrentTenant Tenant() => new(_tenant);

    private SitesTestDbContext Db() =>
        new(new DbContextOptionsBuilder<SitesTestDbContext>().UseInMemoryDatabase(_db).Options, new TestCurrentTenant(_tenant));

    private async Task<WebsiteDto> CreateSiteAsync(string slug)
    {
        await using var ctx = Db();
        var result = await new CreateWebsiteHandler(Tenant(), new SitesRepository(ctx), new UnlimitedPlan(), new NullAudit())
            .Handle(new CreateWebsiteCommand(slug, slug, null, null), CancellationToken.None);
        Assert.True(result.IsSuccess, result.Error?.Description);
        return result.Value!;
    }

    private sealed class OtherDbContext(DbContextOptions<OtherDbContext> options) : DbContext(options);

    private sealed class CountingRepository : Application.Abstractions.ISitesRepository
    {
        public int Lookups { get; private set; }

        public Task<Guid?> FindWebsiteIdForHostAsync(string? subdomainSlug, string? customDomain, CancellationToken ct = default)
        {
            Lookups++;
            return Task.FromResult<Guid?>(null);
        }

        public Task<Application.Abstractions.PublishedSiteRecord?> GetPublishedSnapshotAsync(Guid websiteId, CancellationToken ct = default)
        {
            Lookups++;
            return Task.FromResult<Application.Abstractions.PublishedSiteRecord?>(null);
        }

        public Task<Domain.Entities.Website?> GetWebsiteAsync(Guid websiteId, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<Domain.Entities.Website?> GetWebsiteWithPagesAsync(Guid websiteId, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<Domain.Entities.Page?> GetPageWithSectionsAsync(Guid pageId, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<bool> WebsiteSlugExistsAsync(string slug, Guid? excludeWebsiteId = null, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<Domain.Entities.Template?> GetTemplateAsync(Guid templateId, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<bool> CustomDomainExistsAsync(string domain, Guid? excludeWebsiteId = null, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<int> CountTenantWebsitesAsync(CancellationToken ct = default) => throw new NotSupportedException();
        public Task<IReadOnlyList<Domain.Entities.MediaFile>> ListMediaFilesAsync(Guid? websiteId, int page, int pageSize, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<int> CountMediaFilesAsync(Guid? websiteId, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<Domain.Entities.MediaFile?> GetMediaFileAsync(Guid mediaFileId, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<Domain.Entities.MediaFile?> GetPublicMediaFileAsync(Guid mediaFileId, CancellationToken ct = default) => throw new NotSupportedException();
        public Task AddMediaFileAsync(Domain.Entities.MediaFile mediaFile, CancellationToken ct = default) => throw new NotSupportedException();
        public void RemoveMediaFile(Domain.Entities.MediaFile mediaFile) => throw new NotSupportedException();
        public Task<IReadOnlyList<Domain.Entities.Lead>> ListLeadsAsync(Guid? websiteId, int page, int pageSize, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<Domain.Entities.Lead?> GetLeadAsync(Guid leadId, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<int> CountLeadsAsync(Guid? websiteId, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<int> CountLeadsForFormAsync(Guid formId, CancellationToken ct = default) => throw new NotSupportedException();
        public Task AddLeadAsync(Domain.Entities.Lead lead, CancellationToken ct = default) => throw new NotSupportedException();
        public Task AddWebsiteAsync(Domain.Entities.Website website, CancellationToken ct = default) => throw new NotSupportedException();
        public void RemoveWebsite(Domain.Entities.Website website) => throw new NotSupportedException();
        public Task SaveChangesAsync(CancellationToken ct = default) => throw new NotSupportedException();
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
