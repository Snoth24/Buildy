using System.Text.Json;
using Buildy.BuildingBlocks.Application.Contracts;
using Buildy.BuildingBlocks.Domain.Security;
using Buildy.Modules.Sites.Application.UseCases.Websites;
using Buildy.Modules.Sites.Domain.Constants;
using Buildy.Modules.Sites.Domain.Entities;
using Buildy.Modules.Sites.Domain.Errors;
using Buildy.Modules.Sites.Infrastructure.Persistence;
using Buildy.TestingSupport.MultiTenancy;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Buildy.Modules.Sites.Persistence.Tests;

/// <summary>Tarea 13 (parte B): POST /api/sites/from-ai-proposal.</summary>
public sealed class SitesFromAiProposalTests
{
    [Fact]
    public async Task Approved_proposal_creates_a_draft_with_pages_sections_seo_and_palette()
    {
        var (dbName, tenant) = (Guid.NewGuid().ToString(), Guid.NewGuid());
        var limits = new RecordingPlanLimitService();
        var audit = new RecordingAuditLogger();

        await using (var ctx = CreateDb(tenant, dbName))
        {
            var result = await Handler(ctx, tenant, limits, audit)
                .Handle(new CreateWebsiteFromAiProposalCommand("Patitas Felices", "patitas-felices", SampleProposal()), CancellationToken.None);

            Assert.True(result.IsSuccess, result.Error?.Description);
            Assert.Equal("patitas-felices", result.Value!.Slug);
            Assert.Equal(2, result.Value.Pages.Count);
        }

        await using var verify = CreateDb(tenant, dbName);
        var site = await verify.Websites.Include(w => w.Pages).ThenInclude(p => p.Sections).SingleAsync();
        Assert.Equal(WebsiteStatus.Draft, site.Status);
        Assert.Null(site.PublishedUrl);

        var styles = JsonDocument.Parse(site.GlobalStylesJson).RootElement;
        Assert.Equal("#0F766E", styles.GetProperty("primary").GetString());
        Assert.False(styles.TryGetProperty("accent", out _)); // invalid color dropped

        var siteSeo = JsonDocument.Parse(site.SeoJson).RootElement;
        Assert.Equal("Veterinaria en Lima", siteSeo.GetProperty("defaultTitle").GetString());

        var pages = site.Pages.OrderBy(p => p.Order).ToList();
        Assert.True(pages[0].IsHome);
        Assert.Equal(string.Empty, pages[0].Slug);
        Assert.Equal("servicios", pages[1].Slug);
        Assert.Equal("Servicios | Patitas", pages[1].SeoTitle);
        Assert.Equal("Veterinaria en Lima", pages[0].SeoTitle); // home falls back to the site SEO

        var sections = pages[0].Sections.OrderBy(s => s.Order).ToList();
        Assert.Equal([SectionTypes.Hero, SectionTypes.Services, SectionTypes.Footer], sections.Select(s => s.Type));

        var hero = JsonDocument.Parse(sections[0].PropsJson).RootElement;
        Assert.Equal("Bienvenido a Patitas", hero.GetProperty("headline").GetString());
        Assert.Equal("Cuidamos a tu mascota", hero.GetProperty("subheadline").GetString());
        Assert.Equal("Conócenos", hero.GetProperty("ctaText").GetString());
        Assert.Equal("#servicios", hero.GetProperty("ctaHref").GetString());
        Assert.Equal("#0F766E", hero.GetProperty("accentColor").GetString());

        var services = JsonDocument.Parse(sections[1].PropsJson).RootElement;
        Assert.Equal(["Consultas", "Vacunas"], services.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("title").GetString()));

        var footer = JsonDocument.Parse(sections[2].PropsJson).RootElement;
        Assert.Equal("Patitas Felices", footer.GetProperty("brand").GetString());

        Assert.Contains((PlanLimit.Websites, (string?)null, 1), limits.Registered);
        Assert.Contains((PlanLimit.PagesPerWebsite, site.Id.ToString(), 2), limits.Checked);
        Assert.Contains((PlanLimit.PagesPerWebsite, site.Id.ToString(), 2), limits.Registered);

        var entry = Assert.Single(audit.Entries);
        Assert.Equal(AuditActions.SiteCreated, entry.Action);
        Assert.Equal("laby-ai", entry.Metadata!["source"]);
    }

    [Fact]
    public async Task Markup_and_script_urls_in_the_proposal_are_sanitized()
    {
        var (dbName, tenant) = (Guid.NewGuid().ToString(), Guid.NewGuid());
        var proposal = SampleProposal() with
        {
            Pages =
            [
                new AiPageInput("inicio", "<b>Inicio</b>",
                [
                    new AiSectionInput("hero", "<script>alert(1)</script>Hola", "<img src=x onerror=alert(1)>Texto",
                        new Dictionary<string, string> { ["buttonText"] = "Ir", ["href"] = "javascript:alert(1)" })
                ], null)
            ]
        };

        await using var ctx = CreateDb(tenant, dbName);
        var result = await Handler(ctx, tenant).Handle(new CreateWebsiteFromAiProposalCommand("Mi sitio", "mi-sitio-ia", proposal), CancellationToken.None);
        Assert.True(result.IsSuccess, result.Error?.Description);

        var section = await ctx.Sections.SingleAsync();
        var hero = JsonDocument.Parse(section.PropsJson).RootElement;
        Assert.Equal("Hola", hero.GetProperty("headline").GetString());
        Assert.Equal("Texto", hero.GetProperty("subheadline").GetString());
        Assert.Equal(string.Empty, hero.GetProperty("ctaHref").GetString());
        Assert.Equal("Inicio", (await ctx.Pages.SingleAsync()).Title);
    }

    [Fact]
    public async Task Unknown_section_types_empty_proposals_and_taken_slugs_are_rejected_without_saving()
    {
        var dbName = Guid.NewGuid().ToString();
        var tenant = Guid.NewGuid();
        await using var ctx = CreateDb(tenant, dbName);
        var handler = Handler(ctx, tenant);

        var unknownType = SampleProposal() with
        {
            Pages = [new AiPageInput("inicio", "Inicio", [new AiSectionInput("iframe", "x", null, null)], null)]
        };
        var r1 = await handler.Handle(new CreateWebsiteFromAiProposalCommand("Sitio", "sitio-uno", unknownType), CancellationToken.None);
        Assert.Equal(SiteErrors.InvalidSectionType, r1.Error);

        var empty = SampleProposal() with { Pages = [] };
        var r2 = await handler.Handle(new CreateWebsiteFromAiProposalCommand("Sitio", "sitio-dos", empty), CancellationToken.None);
        Assert.Equal("Sites.Validation", r2.Error!.Code);

        var reserved = await handler.Handle(new CreateWebsiteFromAiProposalCommand("Sitio", "admin", SampleProposal()), CancellationToken.None);
        Assert.Equal(SiteErrors.InvalidSlug, reserved.Error);

        Assert.Equal(0, await ctx.Websites.CountAsync());

        var ok = await handler.Handle(new CreateWebsiteFromAiProposalCommand("Sitio", "sitio-tres", SampleProposal()), CancellationToken.None);
        Assert.True(ok.IsSuccess);

        var otherTenant = Guid.NewGuid();
        await using var otherCtx = CreateDb(otherTenant, dbName);
        var taken = await Handler(otherCtx, otherTenant)
            .Handle(new CreateWebsiteFromAiProposalCommand("Sitio", "sitio-tres", SampleProposal()), CancellationToken.None);
        Assert.Equal(SiteErrors.SlugAlreadyInUse, taken.Error);
    }

    [Fact]
    public async Task Plan_limit_blocks_creation()
    {
        var (dbName, tenant) = (Guid.NewGuid().ToString(), Guid.NewGuid());
        await using var ctx = CreateDb(tenant, dbName);
        var limits = new RecordingPlanLimitService { DenyWebsites = true };

        var result = await Handler(ctx, tenant, limits)
            .Handle(new CreateWebsiteFromAiProposalCommand("Sitio", "sitio-limite", SampleProposal()), CancellationToken.None);

        Assert.Equal("Sites.PlanLimitExceeded", result.Error!.Code);
        Assert.Empty(limits.Registered);
        Assert.Equal(0, await ctx.Websites.CountAsync());
    }

    private static AiProposalInput SampleProposal() => new(
        "Patitas",
        "Veterinaria",
        [
            new AiPageInput("inicio", "Inicio",
            [
                new AiSectionInput("hero", "Bienvenido a Patitas", "Cuidamos a tu mascota",
                    new Dictionary<string, string> { ["buttonText"] = "Conócenos", ["href"] = "#servicios" }),
                new AiSectionInput("services", "Servicios", "Consultas; Vacunas",
                    new Dictionary<string, string> { ["items"] = "Consultas|Vacunas" }),
                new AiSectionInput("footer", null, "© Patitas", null)
            ], null),
            new AiPageInput("servicios", "Servicios",
            [
                new AiSectionInput("text", "Detalle", "Atendemos todos los días.", null)
            ], new AiSeoInput("Servicios | Patitas", "Consultas y vacunas", ["vacunas"]))
        ],
        new AiSeoInput("Veterinaria en Lima", "Clínica veterinaria", ["veterinaria", "lima", "veterinaria"]),
        new AiPaletteInput("#0F766E", "#CCFBF1", "red; background:url(x)", "#FFFFFF", "#111827"),
        "Diseño cálido");

    private static CreateWebsiteFromAiProposalHandler Handler(
        SitesDbContext ctx,
        Guid tenant,
        RecordingPlanLimitService? limits = null,
        RecordingAuditLogger? audit = null) =>
        new(new TestCurrentTenant(tenant), new SitesRepository(ctx), limits ?? new RecordingPlanLimitService(), audit ?? new RecordingAuditLogger());

    private static SitesTestDbContext CreateDb(Guid? tenantId, string dbName) =>
        new(new DbContextOptionsBuilder<SitesTestDbContext>().UseInMemoryDatabase(dbName).Options, new TestCurrentTenant(tenantId));

    private sealed class RecordingAuditLogger : IAuditLogger
    {
        public List<AuditEntry> Entries { get; } = [];

        public Task LogAsync(AuditEntry entry, CancellationToken ct)
        {
            Entries.Add(entry);
            return Task.CompletedTask;
        }
    }

    private sealed class RecordingPlanLimitService : IPlanLimitService
    {
        public bool DenyWebsites { get; init; }
        public List<(PlanLimit Limit, string? Scope, int Amount)> Checked { get; } = [];
        public List<(PlanLimit Limit, string? Scope, int Amount)> Registered { get; } = [];

        public Task<PlanCheckResult> CheckAsync(PlanLimit limit, int requested = 1, CancellationToken ct = default)
        {
            Checked.Add((limit, null, requested));
            var allowed = !(DenyWebsites && limit == PlanLimit.Websites);
            return Task.FromResult(new PlanCheckResult(allowed, limit, 0, allowed ? int.MaxValue : 0, allowed ? null : "Límite de sitios alcanzado."));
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
