using Buildy.BuildingBlocks.Application.Contracts;
using Buildy.BuildingBlocks.Domain.Security;
using Buildy.Modules.Sites.Application.Options;
using Buildy.Modules.Sites.Application.UseCases.Pages;
using Buildy.Modules.Sites.Application.UseCases.Websites;
using Buildy.Modules.Sites.Domain.Constants;
using Buildy.Modules.Sites.Domain.Errors;
using Buildy.Modules.Sites.Infrastructure.Persistence;
using Buildy.TestingSupport.MultiTenancy;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Buildy.Modules.Sites.Persistence.Tests;

public sealed class SitesUseCaseTests
{
    [Fact]
    public async Task Create_duplicate_publish_unpublish_and_cross_tenant_isolation_work()
    {
        var dbName = Guid.NewGuid().ToString();
        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();

        await using (var seedCtx = CreateDb(null, dbName))
        {
            await TemplateSeeder.SeedAsync(seedCtx);
        }

        await using var ctxA = CreateDb(tenantA, dbName);
        var repoA = new SitesRepository(ctxA);
        var currentA = new TestCurrentTenant(tenantA);
        var audit = new RecordingAuditLogger();
        var planLimits = new ConfigurablePlanLimitService();

        var template = await ctxA.Templates.FirstAsync(t => t.Name == "veterinaria-moderna");

        var createHandler = new CreateWebsiteHandler(currentA, repoA, planLimits, audit);
        var createRes = await createHandler.Handle(
            new CreateWebsiteCommand("Vet Huellitas", "vet-huellitas", "Clínica vet", template.Id),
            CancellationToken.None);

        Assert.True(createRes.IsSuccess);
        Assert.Equal("draft", createRes.Value!.Status);
        Assert.Equal(3, createRes.Value.Pages.Count);
        Assert.Contains(audit.Entries, e => e.Action == AuditActions.SiteCreated);

        // Duplicate within same tenant
        var dupHandler = new DuplicateWebsiteHandler(currentA, repoA, planLimits, audit);
        var dupRes = await dupHandler.Handle(
            new DuplicateWebsiteCommand(createRes.Value.Id, "Vet Huellitas 2", "vet-huellitas-2"),
            CancellationToken.None);

        Assert.True(dupRes.IsSuccess);
        Assert.Equal(3, dupRes.Value!.Pages.Count);
        Assert.Contains(audit.Entries, e => e.Action == AuditActions.SiteDuplicated);

        // Publish & unpublish
        var publishHandler = new PublishWebsiteHandler(currentA, repoA, new SitesOptions { BaseDomain = "buildy.local" }, audit);
        var pubRes = await publishHandler.Handle(new PublishWebsiteCommand(createRes.Value.Id), CancellationToken.None);
        Assert.True(pubRes.IsSuccess);
        Assert.Equal("published", pubRes.Value!.Status);
        Assert.Equal("https://vet-huellitas.buildy.local", pubRes.Value.PublishedUrl);
        Assert.Contains(audit.Entries, e => e.Action == AuditActions.SitePublished);

        var unpubHandler = new UnpublishWebsiteHandler(currentA, repoA, audit);
        var unpubRes = await unpubHandler.Handle(new UnpublishWebsiteCommand(createRes.Value.Id), CancellationToken.None);
        Assert.True(unpubRes.IsSuccess);
        Assert.Equal("unpublished", unpubRes.Value!.Status);
        Assert.Contains(audit.Entries, e => e.Action == AuditActions.SiteUnpublished);

        // Tenant B cannot read, update, publish or delete Tenant A's website.
        await using var ctxB = CreateDb(tenantB, dbName);
        var repoB = new SitesRepository(ctxB);
        var currentB = new TestCurrentTenant(tenantB);
        Assert.Null(await repoB.GetWebsiteAsync(createRes.Value.Id));

        var updateB = new UpdateWebsiteHandler(currentB, repoB, audit);
        var crossUpdate = await updateB.Handle(
            new UpdateWebsiteCommand(createRes.Value.Id, "Hack", null, null, null, null, null),
            CancellationToken.None);
        Assert.True(crossUpdate.IsFailure);
        Assert.Equal(SiteErrors.WebsiteNotFound, crossUpdate.Error);

        var crossPublish = await new PublishWebsiteHandler(
                currentB,
                repoB,
                new SitesOptions { BaseDomain = "buildy.local" },
                audit)
            .Handle(new PublishWebsiteCommand(createRes.Value.Id), CancellationToken.None);
        Assert.True(crossPublish.IsFailure);
        Assert.Equal(SiteErrors.WebsiteNotFound, crossPublish.Error);

        var deleteB = new DeleteWebsiteHandler(currentB, repoB, planLimits, audit);
        var crossDelete = await deleteB.Handle(new DeleteWebsiteCommand(createRes.Value.Id), CancellationToken.None);
        Assert.True(crossDelete.IsFailure);
        Assert.Equal(SiteErrors.WebsiteNotFound, crossDelete.Error);
    }

    [Fact]
    public async Task Plan_limits_block_website_and_page_creation_when_exceeded()
    {
        var dbName = Guid.NewGuid().ToString();
        var tenantId = Guid.NewGuid();
        await using var ctx = CreateDb(tenantId, dbName);
        var repo = new SitesRepository(ctx);
        var current = new TestCurrentTenant(tenantId);
        var audit = new RecordingAuditLogger();
        var denyWebsites = new ConfigurablePlanLimitService { AllowWebsites = false };

        var createHandler = new CreateWebsiteHandler(current, repo, denyWebsites, audit);
        var denied = await createHandler.Handle(
            new CreateWebsiteCommand("Mi Sitio", "mi-sitio", null, null),
            CancellationToken.None);

        Assert.True(denied.IsFailure);
        Assert.Equal("Sites.PlanLimitExceeded", denied.Error!.Code);

        // Now allow 1 website, deny extra pages
        var limitPages = new ConfigurablePlanLimitService { AllowPages = false };
        var okHandler = new CreateWebsiteHandler(current, repo, new ConfigurablePlanLimitService(), audit);
        var created = await okHandler.Handle(new CreateWebsiteCommand("Mi Sitio", "mi-sitio", null, null), CancellationToken.None);
        Assert.True(created.IsSuccess);

        var pageHandler = new CreatePageHandler(current, repo, limitPages);
        var pageDenied = await pageHandler.Handle(
            new CreatePageCommand(created.Value!.Id, "Servicios", "servicios", null),
            CancellationToken.None);
        Assert.True(pageDenied.IsFailure);
        Assert.Equal("Sites.PlanLimitExceeded", pageDenied.Error!.Code);
    }

    [Fact]
    public async Task Save_page_sections_validates_section_types_and_preserves_order()
    {
        var dbName = Guid.NewGuid().ToString();
        var tenantId = Guid.NewGuid();
        await using var ctx = CreateDb(tenantId, dbName);
        var repo = new SitesRepository(ctx);
        var current = new TestCurrentTenant(tenantId);
        var audit = new RecordingAuditLogger();

        var created = await new CreateWebsiteHandler(current, repo, new ConfigurablePlanLimitService(), audit)
            .Handle(new CreateWebsiteCommand("Sitio Demo", "sitio-demo", null, null), CancellationToken.None);
        var pageId = created.Value!.Pages[0].Id;

        var saveHandler = new SavePageSectionsHandler(current, repo, new NoPlanLimits());
        var invalid = await saveHandler.Handle(
            new SavePageSectionsCommand(pageId, [new SectionInput("invalid-type", "Bad", null, null)]),
            CancellationToken.None);
        Assert.True(invalid.IsFailure);
        Assert.Equal(SiteErrors.InvalidSectionType, invalid.Error);

        var valid = await saveHandler.Handle(
            new SavePageSectionsCommand(pageId,
            [
                new SectionInput(SectionTypes.Hero, "Portada", """{"headline":"Hola"}""", null),
                new SectionInput(SectionTypes.Whatsapp, "WhatsApp", """{"phoneNumber":"51999123456"}""", null)
            ]),
            CancellationToken.None);
        Assert.True(valid.IsSuccess);
        Assert.Equal(2, valid.Value!.Sections.Count);
        Assert.Equal(SectionTypes.Hero, valid.Value.Sections[0].Type);
        Assert.Equal(SectionTypes.Whatsapp, valid.Value.Sections[1].Type);
    }

    private static SitesTestDbContext CreateDb(Guid? tenantId, string dbName)
    {
        var options = new DbContextOptionsBuilder<SitesTestDbContext>()
            .UseInMemoryDatabase(dbName)
            .Options;
        return new SitesTestDbContext(options, new TestCurrentTenant(tenantId));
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

    private sealed class ConfigurablePlanLimitService : IPlanLimitService
    {
        public bool AllowWebsites { get; init; } = true;
        public bool AllowPages { get; init; } = true;

        public Task<PlanCheckResult> CheckAsync(PlanLimit limit, int requested = 1, CancellationToken ct = default)
        {
            var allowed = limit switch
            {
                PlanLimit.Websites => AllowWebsites,
                PlanLimit.PagesPerWebsite => AllowPages,
                _ => true
            };
            return Task.FromResult(new PlanCheckResult(
                allowed,
                limit,
                0,
                allowed ? 10 : 0,
                allowed ? null : $"Limit {limit} exceeded."));
        }

        public Task RegisterUsageAsync(PlanLimit limit, int amount, CancellationToken ct = default) =>
            Task.CompletedTask;
    }
}
