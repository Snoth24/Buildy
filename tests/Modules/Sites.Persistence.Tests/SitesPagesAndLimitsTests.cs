using System.Text.Json;
using Buildy.BuildingBlocks.Application.Contracts;
using Buildy.BuildingBlocks.Domain.Security;
using Buildy.Modules.Sites.Application.Content;
using Buildy.Modules.Sites.Application.Contracts;
using Buildy.Modules.Sites.Application.UseCases.Pages;
using Buildy.Modules.Sites.Application.UseCases.Websites;
using Buildy.Modules.Sites.Domain.Constants;
using Buildy.Modules.Sites.Domain.Errors;
using Buildy.Modules.Sites.Infrastructure.Persistence;
using Buildy.TestingSupport.MultiTenancy;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Buildy.Modules.Sites.Persistence.Tests;

/// <summary>
/// Tarea 7: saving builder content, server-side sanitization, optimistic concurrency, global
/// subdomain uniqueness and plan quota accounting (websites and pages per website).
/// </summary>
public sealed class SitesPagesAndLimitsTests
{
    private static readonly Guid VetTemplateId = new("10000000-0000-0000-0000-000000000001");

    [Fact]
    public async Task Saving_sections_updates_existing_ones_in_place_adds_new_and_removes_missing()
    {
        var (dbName, tenant) = (Guid.NewGuid().ToString(), Guid.NewGuid());
        var site = await CreateSiteAsync(dbName, tenant, "sitio-demo");
        var pageId = site.Pages[0].Id;

        PageDto first;
        await using (var ctx = CreateDb(tenant, dbName))
        {
            var result = await SaveAsync(ctx, tenant, pageId,
            [
                new SectionInput(SectionTypes.Hero, "Portada", """{"headline":"Hola"}""", null),
                new SectionInput(SectionTypes.Text, "Texto", """{"body":"Uno"}""", null)
            ]);
            Assert.True(result.IsSuccess, result.Error?.Description);
            first = result.Value!;
        }

        var heroId = first.Sections[0].Id;
        var textId = first.Sections[1].Id;

        // New context (like a new request): reorder, edit the hero, drop the text, add a CTA
        // whose client-side id is not a server id.
        PageDto second;
        await using (var ctx = CreateDb(tenant, dbName))
        {
            var result = await SaveAsync(ctx, tenant, pageId,
            [
                new SectionInput(SectionTypes.Cta, "CTA", """{"title":"Llámanos"}""", null, Id: Guid.NewGuid().ToString()),
                new SectionInput(SectionTypes.Hero, "Portada", """{"headline":"Hola de nuevo"}""", """{"backgroundColor":"#ffffff"}""", Id: heroId.ToString())
            ], first.UpdatedAtUtc);
            Assert.True(result.IsSuccess, result.Error?.Description);
            second = result.Value!;
        }

        Assert.Equal([SectionTypes.Cta, SectionTypes.Hero], second.Sections.Select(s => s.Type));
        Assert.Equal(heroId, second.Sections[1].Id);
        Assert.Equal("Hola de nuevo", second.Sections[1].Props.GetProperty("headline").GetString());
        Assert.Equal(JsonValueKind.Object, second.Sections[1].Styles.ValueKind);

        await using var verify = CreateDb(tenant, dbName);
        var stored = await verify.Sections.Where(s => s.PageId == pageId).OrderBy(s => s.Order).ToListAsync();
        Assert.Equal(2, stored.Count);
        Assert.DoesNotContain(stored, s => s.Id == textId);
    }

    [Fact]
    public async Task Saving_sections_sanitizes_markup_and_script_urls_and_rejects_non_objects()
    {
        var (dbName, tenant) = (Guid.NewGuid().ToString(), Guid.NewGuid());
        var site = await CreateSiteAsync(dbName, tenant, "sitio-xss");
        var pageId = site.Pages[0].Id;

        await using var ctx = CreateDb(tenant, dbName);
        var saved = await SaveAsync(ctx, tenant, pageId,
        [
            new SectionInput(
                SectionTypes.Hero,
                "<b>Portada</b>",
                """{"headline":"<script>alert(1)</script>Hola <img src=x onerror=alert(1)>mundo","ctaHref":" JaVa\tScript:alert(1)","items":[{"title":"<i>Uno</i>","imageUrl":"data:text/html;base64,AAA"}]}""",
                """{"backgroundColor":"#fff","backgroundImage":"url(javascript:alert(1))","padding":"1rem;position:fixed"}""")
        ]);

        Assert.True(saved.IsSuccess, saved.Error?.Description);
        var hero = saved.Value!.Sections[0];
        Assert.Equal("Portada", hero.Name);
        Assert.Equal("Hola mundo", hero.Props.GetProperty("headline").GetString());
        Assert.Equal(string.Empty, hero.Props.GetProperty("ctaHref").GetString());
        var item = hero.Props.GetProperty("items")[0];
        Assert.Equal("Uno", item.GetProperty("title").GetString());
        Assert.Equal(string.Empty, item.GetProperty("imageUrl").GetString());
        Assert.Equal("#fff", hero.Styles.GetProperty("backgroundColor").GetString());
        Assert.False(hero.Styles.TryGetProperty("backgroundImage", out _));
        Assert.False(hero.Styles.TryGetProperty("padding", out _));

        var notAnObject = await SaveAsync(ctx, tenant, pageId, [new SectionInput(SectionTypes.Text, null, "[1,2]", null)]);
        Assert.Equal(SiteErrors.InvalidSectionContent, notAnObject.Error);

        var tooLarge = new string('a', SectionContentSanitizer.MaxJsonLength);
        var oversized = await SaveAsync(ctx, tenant, pageId, [new SectionInput(SectionTypes.Text, null, $$"""{"body":"{{tooLarge}}"}""", null)]);
        Assert.Equal(SiteErrors.InvalidSectionContent, oversized.Error);
    }

    [Fact]
    public async Task Saving_with_a_stale_version_returns_a_conflict()
    {
        var (dbName, tenant) = (Guid.NewGuid().ToString(), Guid.NewGuid());
        var site = await CreateSiteAsync(dbName, tenant, "sitio-version");
        var pageId = site.Pages[0].Id;
        var staleVersion = site.Pages[0].UpdatedAtUtc.AddMinutes(-5);

        await using var ctx = CreateDb(tenant, dbName);
        var result = await SaveAsync(ctx, tenant, pageId, [new SectionInput(SectionTypes.Text, null, "{}", null)], staleVersion);

        Assert.True(result.IsFailure);
        Assert.Equal(SiteErrors.PageVersionConflict, result.Error);
    }

    [Fact]
    public async Task Saving_a_form_preserves_valid_fields_and_rejects_duplicate_field_names()
    {
        var (dbName, tenant) = (Guid.NewGuid().ToString(), Guid.NewGuid());
        var site = await CreateSiteAsync(dbName, tenant, "form-validation");
        var pageId = site.Pages[0].Id;

        await using var ctx = CreateDb(tenant, dbName);
        var valid = await SaveAsync(ctx, tenant, pageId,
        [
            new SectionInput(
                SectionTypes.Form,
                "Contacto",
                """{"fields":[{"name":"email","label":"Correo","type":"email","isRequired":true}]}""",
                null)
        ]);
        Assert.True(valid.IsSuccess, valid.Error?.Description);
        Assert.Equal("email", valid.Value!.Sections[0].Props.GetProperty("fields")[0].GetProperty("name").GetString());
        Assert.True(valid.Value.Sections[0].Props.GetProperty("fields")[0].GetProperty("isRequired").GetBoolean());

        var duplicate = await SaveAsync(ctx, tenant, pageId,
        [
            new SectionInput(
                SectionTypes.Form,
                "Contacto",
                """{"fields":[{"name":"email","label":"Correo","type":"email"},{"name":"email","label":"Correo alternativo","type":"text"}]}""",
                null)
        ]);
        Assert.Equal(SiteErrors.InvalidFormDefinition, duplicate.Error);
    }

    [Fact]
    public async Task Another_tenant_cannot_save_sections_of_a_page_it_does_not_own()
    {
        var dbName = Guid.NewGuid().ToString();
        var owner = Guid.NewGuid();
        var site = await CreateSiteAsync(dbName, owner, "sitio-ajeno");

        var intruder = Guid.NewGuid();
        await using var ctx = CreateDb(intruder, dbName);
        var result = await SaveAsync(ctx, intruder, site.Pages[0].Id, [new SectionInput(SectionTypes.Text, null, "{}", null)]);

        Assert.Equal(SiteErrors.PageNotFound, result.Error);
    }

    [Fact]
    public async Task Subdomain_slugs_are_unique_across_tenants_and_reserved_names_are_rejected()
    {
        var dbName = Guid.NewGuid().ToString();
        await CreateSiteAsync(dbName, Guid.NewGuid(), "mi-negocio");

        var otherTenant = Guid.NewGuid();
        await using var ctx = CreateDb(otherTenant, dbName);
        var handler = new CreateWebsiteHandler(new TestCurrentTenant(otherTenant), new SitesRepository(ctx), new RecordingPlanLimitService(), new NullAuditLogger());

        var taken = await handler.Handle(new CreateWebsiteCommand("Mi Negocio", "mi-negocio", null, null), CancellationToken.None);
        Assert.Equal(SiteErrors.SlugAlreadyInUse, taken.Error);

        var reserved = await handler.Handle(new CreateWebsiteCommand("Admin", "admin", null, null), CancellationToken.None);
        Assert.Equal(SiteErrors.InvalidSlug, reserved.Error);
    }

    [Fact]
    public async Task Plan_usage_counts_websites_and_pages_per_website_and_is_released_on_delete()
    {
        var dbName = Guid.NewGuid().ToString();
        var tenant = Guid.NewGuid();
        var limits = new RecordingPlanLimitService();

        await using (var seed = CreateDb(null, dbName))
        {
            await TemplateSeeder.SeedAsync(seed);
        }

        await using var ctx = CreateDb(tenant, dbName);
        var current = new TestCurrentTenant(tenant);
        var repo = new SitesRepository(ctx);
        var audit = new NullAuditLogger();

        var created = await new CreateWebsiteHandler(current, repo, limits, audit)
            .Handle(new CreateWebsiteCommand("Vet", "vet-uno", null, VetTemplateId), CancellationToken.None);
        Assert.True(created.IsSuccess, created.Error?.Description);
        var siteId = created.Value!.Id;
        var templatePages = created.Value.Pages.Count;

        Assert.Contains((PlanLimit.Websites, (string?)null, 1), limits.Registered);
        Assert.Contains((PlanLimit.PagesPerWebsite, siteId.ToString(), templatePages), limits.Registered);
        Assert.Contains((PlanLimit.PagesPerWebsite, siteId.ToString(), templatePages), limits.Checked);

        var page = await new CreatePageHandler(current, repo, limits)
            .Handle(new CreatePageCommand(siteId, "Promociones", null, null), CancellationToken.None);
        Assert.True(page.IsSuccess, page.Error?.Description);
        Assert.Contains((PlanLimit.PagesPerWebsite, siteId.ToString(), 1), limits.Registered);

        // The new page was persisted on the existing website.
        await using (var verify = CreateDb(tenant, dbName))
        {
            Assert.Equal(templatePages + 1, await verify.Pages.CountAsync(p => p.WebsiteId == siteId));
        }

        var deleted = await new DeleteWebsiteHandler(current, repo, limits, audit)
            .Handle(new DeleteWebsiteCommand(siteId), CancellationToken.None);
        Assert.True(deleted.IsSuccess);
        Assert.Contains((PlanLimit.Websites, (string?)null, -1), limits.Registered);
        Assert.Contains((PlanLimit.PagesPerWebsite, siteId.ToString(), -(templatePages + 1)), limits.Registered);
    }

    [Fact]
    public async Task Template_catalog_is_part_of_the_model_seed()
    {
        var dbName = Guid.NewGuid().ToString();
        await using var ctx = CreateDb(Guid.NewGuid(), dbName);
        await ctx.Database.EnsureCreatedAsync();

        Assert.Equal(5, await ctx.Templates.CountAsync(t => t.IsActive));
    }

    private static async Task<WebsiteDto> CreateSiteAsync(string dbName, Guid tenant, string slug)
    {
        await using var ctx = CreateDb(tenant, dbName);
        var result = await new CreateWebsiteHandler(new TestCurrentTenant(tenant), new SitesRepository(ctx), new RecordingPlanLimitService(), new NullAuditLogger())
            .Handle(new CreateWebsiteCommand(slug, slug, null, null), CancellationToken.None);
        Assert.True(result.IsSuccess, result.Error?.Description);
        return result.Value!;
    }

    private static Task<BuildingBlocks.SharedKernel.Domain.Result<PageDto>> SaveAsync(
        SitesDbContext ctx,
        Guid tenant,
        Guid pageId,
        IReadOnlyList<SectionInput> sections,
        DateTimeOffset? expected = null) =>
        new SavePageSectionsHandler(new TestCurrentTenant(tenant), new SitesRepository(ctx), new NoPlanLimits())
            .Handle(new SavePageSectionsCommand(pageId, sections, expected), CancellationToken.None);

    private static SitesTestDbContext CreateDb(Guid? tenantId, string dbName) =>
        new(new DbContextOptionsBuilder<SitesTestDbContext>().UseInMemoryDatabase(dbName).Options, new TestCurrentTenant(tenantId));

    private sealed class NullAuditLogger : IAuditLogger
    {
        public Task LogAsync(AuditEntry entry, CancellationToken ct) => Task.CompletedTask;
    }

    /// <summary>Unlimited plan that records every check and usage registration (scope null = tenant-wide).</summary>
    private sealed class RecordingPlanLimitService : IPlanLimitService
    {
        public List<(PlanLimit Limit, string? Scope, int Amount)> Checked { get; } = [];
        public List<(PlanLimit Limit, string? Scope, int Amount)> Registered { get; } = [];

        public Task<PlanCheckResult> CheckAsync(PlanLimit limit, int requested = 1, CancellationToken ct = default)
        {
            Checked.Add((limit, null, requested));
            return Task.FromResult(new PlanCheckResult(true, limit, 0, int.MaxValue, null));
        }

        public Task<PlanCheckResult> CheckScopedAsync(PlanLimit limit, string scopeKey, int requested = 1, CancellationToken ct = default)
        {
            Checked.Add((limit, scopeKey, requested));
            return Task.FromResult(new PlanCheckResult(true, limit, 0, int.MaxValue, null));
        }

        public Task RegisterUsageAsync(PlanLimit limit, int amount, CancellationToken ct = default)
        {
            Registered.Add((limit, null, amount));
            return Task.CompletedTask;
        }

        public Task RegisterScopedUsageAsync(PlanLimit limit, string scopeKey, int amount, CancellationToken ct = default)
        {
            Registered.Add((limit, scopeKey, amount));
            return Task.CompletedTask;
        }
    }
}
