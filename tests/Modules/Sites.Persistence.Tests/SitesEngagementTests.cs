using System.Text.Json;
using Buildy.BuildingBlocks.Application.Caching;
using Buildy.BuildingBlocks.Application.Contracts;
using Buildy.BuildingBlocks.Domain.MultiTenancy;
using Buildy.BuildingBlocks.Domain.Security;
using Buildy.Modules.Sites.Application.Abstractions;
using Buildy.Modules.Sites.Application.Caching;
using Buildy.Modules.Sites.Application.Content;
using Buildy.Modules.Sites.Application.Contracts;
using Buildy.Modules.Sites.Application.Options;
using Buildy.Modules.Sites.Application.Publishing;
using Buildy.Modules.Sites.Application.UseCases.Engagement;
using Buildy.Modules.Sites.Application.UseCases.Pages;
using Buildy.Modules.Sites.Domain.Constants;
using Buildy.Modules.Sites.Domain.Entities;
using Buildy.Modules.Sites.Domain.Errors;
using Buildy.Modules.Sites.Infrastructure.Persistence;
using Buildy.TestingSupport.MultiTenancy;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Buildy.Modules.Sites.Persistence.Tests;

public sealed class SitesEngagementTests
{
    [Fact]
    public async Task Published_form_is_rendered_and_capture_creates_a_tenant_scoped_lead()
    {
        var (databaseName, tenantId) = (Guid.NewGuid().ToString(), Guid.NewGuid());
        var (websiteId, pageId, formId, snapshot) = await SeedPublishedFormAsync(databaseName, tenantId);
        var html = PublishedSiteRenderer.RenderPage(snapshot, snapshot.Pages[0], "demo.buildy.test");

        Assert.Contains("method=\"post\" action=\"/api/sites/public/leads\"", html);
        Assert.Contains($"name=\"websiteId\" value=\"{websiteId}\"", html);
        Assert.Contains($"name=\"pageId\" value=\"{pageId}\"", html);
        Assert.Contains($"name=\"formId\" value=\"{formId}\"", html);
        Assert.Contains("name=\"email\" type=\"email\" required", html);
        Assert.DoesNotContain("disabled", html);

        var tenant = new MutableTestTenant(null);
        await using var context = CreateDb(tenant, databaseName);
        var handler = new CapturePublicLeadHandler(
            tenant,
            tenant,
            new SitesRepository(context),
            new UnlimitedPlanLimitService(),
            new NullAuditLogger(),
            TimeProvider.System);
        var captured = await handler.Handle(
            new CapturePublicLeadCommand(
                websiteId,
                pageId,
                formId,
                new Dictionary<string, JsonElement>
                {
                    ["email"] = JsonSerializer.SerializeToElement("cliente@example.com")
                }),
            CancellationToken.None);

        Assert.True(captured.IsSuccess, captured.Error?.Description);
        Assert.Equal(tenantId, tenant.TenantId);
        Assert.Equal("form", captured.Value!.Source);
        Assert.Equal(formId, captured.Value.FormId);
        Assert.Equal("cliente@example.com", captured.Value.Data.GetProperty("email").GetString());
        Assert.Single(await context.Leads.ToListAsync());
        await using var foreignContext = CreateDb(new TestCurrentTenant(Guid.NewGuid()), databaseName);
        Assert.Null(await new SitesRepository(foreignContext).GetLeadAsync(captured.Value.Id));
    }

    [Fact]
    public async Task Public_capture_rejects_invalid_values_and_non_published_forms()
    {
        var (databaseName, tenantId) = (Guid.NewGuid().ToString(), Guid.NewGuid());
        var (websiteId, pageId, formId, _) = await SeedPublishedFormAsync(databaseName, tenantId);
        await using var context = CreateDb(new TestCurrentTenant(tenantId), databaseName);
        var handler = new CapturePublicLeadHandler(
            new TestCurrentTenant(tenantId),
            new MutableTestTenant(null),
            new SitesRepository(context),
            new UnlimitedPlanLimitService(),
            new NullAuditLogger(),
            TimeProvider.System);

        var invalidEmail = await handler.Handle(
            new CapturePublicLeadCommand(
                websiteId,
                pageId,
                formId,
                new Dictionary<string, JsonElement>
                {
                    ["email"] = JsonSerializer.SerializeToElement("not-an-email")
                }),
            CancellationToken.None);
        var unknownForm = await handler.Handle(
            new CapturePublicLeadCommand(
                websiteId,
                pageId,
                Guid.NewGuid(),
                new Dictionary<string, JsonElement>
                {
                    ["email"] = JsonSerializer.SerializeToElement("cliente@example.com")
                }),
            CancellationToken.None);

        Assert.Equal(SiteErrors.InvalidLeadSubmission, invalidEmail.Error);
        Assert.Equal(SiteErrors.InvalidLeadSubmission, unknownForm.Error);
        Assert.Empty(await context.Leads.ToListAsync());
    }

    [Fact]
    public async Task Media_library_queries_remain_tenant_scoped()
    {
        var (databaseName, tenantA, tenantB) = (Guid.NewGuid().ToString(), Guid.NewGuid(), Guid.NewGuid());
        var mediaA = MediaFile.Create(
            tenantA, null, "a.png", "a.png", "image/png", 8, $"{tenantA:N}/a.png", "/a.png", Guid.NewGuid());
        var mediaB = MediaFile.Create(
            tenantB, null, "b.png", "b.png", "image/png", 8, $"{tenantB:N}/b.png", "/b.png", Guid.NewGuid());

        await using (var contextA = CreateDb(new TestCurrentTenant(tenantA), databaseName))
        {
            contextA.MediaFiles.Add(mediaA);
            await contextA.SaveChangesAsync();
        }

        await using (var contextB = CreateDb(new TestCurrentTenant(tenantB), databaseName))
        {
            contextB.MediaFiles.Add(mediaB);
            await contextB.SaveChangesAsync();
        }

        await using var readA = CreateDb(new TestCurrentTenant(tenantA), databaseName);
        var repository = new SitesRepository(readA);
        var files = await repository.ListMediaFilesAsync(null, 1, 20);
        var foreignFile = await repository.GetMediaFileAsync(mediaB.Id);

        Assert.Collection(files, file => Assert.Equal(mediaA.Id, file.Id));
        Assert.Null(foreignFile);
    }

    [Fact]
    public async Task WhatsApp_update_refreshes_only_published_configuration()
    {
        var (databaseName, tenantId) = (Guid.NewGuid().ToString(), Guid.NewGuid());
        var (websiteId, pageId, formId, originalSnapshot) = await SeedPublishedFormAsync(databaseName, tenantId);
        await using var context = CreateDb(new TestCurrentTenant(tenantId), databaseName);
        var repository = new SitesRepository(context);
        var editedDraft = await new SavePageSectionsHandler(new TestCurrentTenant(tenantId), repository, new NoPlanLimits())
            .Handle(
                new SavePageSectionsCommand(pageId,
                [
                    new SectionInput(SectionTypes.Text, "Draft", """{"body":"Unpublished draft"}""", null)
                ]),
                CancellationToken.None);
        Assert.True(editedDraft.IsSuccess);

        var handler = new UpdateWhatsAppConfigHandler(
            new TestCurrentTenant(tenantId),
            repository,
            new NullAuditLogger());
        var invalidPhone = await handler.Handle(
            new UpdateWhatsAppConfigCommand(
                websiteId,
                new UpdateWhatsAppConfigRequest { PhoneNumber = "123abc", IsActive = true }),
            CancellationToken.None);
        Assert.Equal(SiteErrors.Validation("Enter a valid WhatsApp phone number."), invalidPhone.Error);

        var updated = await handler.Handle(
            new UpdateWhatsAppConfigCommand(
                websiteId,
                new UpdateWhatsAppConfigRequest
                {
                    PhoneNumber = "+51 999 888 777",
                    DefaultMessage = "Hola",
                    IsActive = true
                }),
            CancellationToken.None);
        Assert.True(updated.IsSuccess, updated.Error?.Description);
        Assert.Equal("51999888777", updated.Value!.PhoneNumber);

        var snapshot = PublishedSiteSnapshot.FromJson((await repository.GetPublishedSnapshotAsync(websiteId))?.SnapshotJson);
        Assert.NotNull(snapshot);
        Assert.True(snapshot!.WhatsApp.GetProperty("isActive").GetBoolean());
        Assert.Equal(formId, Assert.Single(snapshot.Pages[0].Sections).Id);
        Assert.Equal("Contacto", snapshot.Pages[0].Sections[0].Props.GetProperty("title").GetString());
        Assert.DoesNotContain("Unpublished draft", snapshot.Pages[0].Sections[0].Props.GetRawText());
        Assert.Single(originalSnapshot.Pages);
    }

    [Fact]
    public async Task WhatsApp_update_invalidates_the_cached_public_snapshot()
    {
        var (databaseName, tenantId) = (Guid.NewGuid().ToString(), Guid.NewGuid());
        var (websiteId, _, _, _) = await SeedPublishedFormAsync(databaseName, tenantId);
        await using var context = CreateDb(new TestCurrentTenant(tenantId), databaseName);
        var cache = new RecordingCache();

        var updated = await new UpdateWhatsAppConfigHandler(
                new TestCurrentTenant(tenantId),
                new SitesRepository(context),
                new NullAuditLogger(),
                cache)
            .Handle(
                new UpdateWhatsAppConfigCommand(
                    websiteId,
                    new UpdateWhatsAppConfigRequest { PhoneNumber = "+51 999 888 777", IsActive = true }),
                CancellationToken.None);

        Assert.True(updated.IsSuccess, updated.Error?.Description);
        Assert.Contains(PublishedSiteCache.WebsiteTag(websiteId), cache.RemovedTags);
        Assert.Contains(SitesCache.EditorTag(websiteId), cache.RemovedTags);
        Assert.DoesNotContain(PublishedSiteCache.HostsTag, cache.RemovedTags);
    }

    private sealed class RecordingCache : ICacheService
    {
        public List<string> RemovedTags { get; } = [];

        public async Task<T> GetOrCreateAsync<T>(string key, Func<CancellationToken, ValueTask<T>> factory, CacheOptions? options = null, IEnumerable<string>? tags = null, CancellationToken ct = default) =>
            await factory(ct);

        public Task RemoveAsync(string key, CancellationToken ct = default) => Task.CompletedTask;

        public Task RemoveByTagAsync(string tag, CancellationToken ct = default)
        {
            RemovedTags.Add(tag);
            return Task.CompletedTask;
        }
    }

    [Fact]
    public void Media_upload_requires_an_allowed_signature_and_respects_the_configured_limit()
    {
        var options = new SitesOptions { MaxMediaFileSizeBytes = 8 };
        var pngHeader = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };

        Assert.True(MediaFilePolicy.IsValid(pngHeader, "image/png", options));
        Assert.False(MediaFilePolicy.IsValid(pngHeader, "image/jpeg", options));
        Assert.False(MediaFilePolicy.IsValid([.. pngHeader, 0x00], "image/png", options));
        Assert.False(MediaFilePolicy.IsValid(pngHeader, "image/svg+xml", options));
    }

    [Fact]
    public void Form_definition_rejects_reserved_duplicate_and_unsupported_fields()
    {
        using var duplicate = JsonDocument.Parse(
            """{"fields":[{"name":"email","label":"Correo","type":"email"},{"name":"email","label":"Otro","type":"text"}]}""");
        using var reserved = JsonDocument.Parse(
            """{"fields":[{"name":"formId","label":"Formulario","type":"text"}]}""");
        using var unsupported = JsonDocument.Parse(
            """{"fields":[{"name":"plan","label":"Plan","type":"select"}]}""");

        Assert.False(SiteFormDefinition.TryParse(duplicate.RootElement, out _));
        Assert.False(SiteFormDefinition.TryParse(reserved.RootElement, out _));
        Assert.False(SiteFormDefinition.TryParse(unsupported.RootElement, out _));
    }

    [Fact]
    public void Existing_published_snapshots_without_page_ids_remain_readable()
    {
        var websiteId = Guid.NewGuid();
        var json = $$"""
            {
              "version": 1,
              "websiteId": "{{websiteId}}",
              "name": "Demo",
              "globalStyles": {},
              "seo": {},
              "whatsApp": {},
              "pages": [{
                "slug": "",
                "title": "Inicio",
                "isHome": true,
                "seo": { "title": null, "description": null, "keywords": null, "noIndex": false },
                "sections": []
              }],
              "publishedAtUtc": "2026-01-01T00:00:00Z"
            }
            """;

        var snapshot = PublishedSiteSnapshot.FromJson(json);

        Assert.NotNull(snapshot);
        Assert.Equal(Guid.Empty, snapshot!.Pages[0].Id);
    }

    private static async Task<(Guid WebsiteId, Guid PageId, Guid FormId, PublishedSiteSnapshot Snapshot)> SeedPublishedFormAsync(
        string databaseName,
        Guid tenantId)
    {
        var tenant = new TestCurrentTenant(tenantId);
        await using var context = CreateDb(tenant, databaseName);
        var website = Website.Create(tenantId, "Demo", "demo-form").Value!;
        var page = website.AddPage("Inicio", string.Empty, isHome: true).Value!;
        var section = page.AddSection(
            SectionTypes.Form,
            "Contacto",
            """{"title":"Contacto","submitText":"Enviar","fields":[{"name":"email","label":"Correo","type":"email","isRequired":true}]}""");
        var snapshot = PublishedSiteSnapshot.From(website, DateTimeOffset.UtcNow);
        var published = website.Publish("buildy.test", snapshot.ToJson());
        Assert.True(published.IsSuccess, published.Error?.Description);
        context.Websites.Add(website);
        await context.SaveChangesAsync();

        return (website.Id, page.Id, section.Id, snapshot);
    }

    private static SitesTestDbContext CreateDb(ICurrentTenant tenant, string databaseName) =>
        new(
            new DbContextOptionsBuilder<SitesTestDbContext>()
                .UseInMemoryDatabase(databaseName)
                .Options,
            tenant);

    private sealed class MutableTestTenant(Guid? tenantId) : ICurrentTenant, ITenantContextSetter
    {
        public Guid? TenantId { get; private set; } = tenantId;

        public void Set(Guid id)
        {
            if (id == Guid.Empty || (TenantId is Guid current && current != id))
            {
                throw new InvalidOperationException("The tenant context is invalid.");
            }

            TenantId = id;
        }
    }

    private sealed class UnlimitedPlanLimitService : IPlanLimitService
    {
        public Task<PlanCheckResult> CheckAsync(PlanLimit limit, int requested = 1, CancellationToken ct = default) =>
            Task.FromResult(new PlanCheckResult(true, limit, 0, int.MaxValue, null));

        public Task RegisterUsageAsync(PlanLimit limit, int amount, CancellationToken ct = default) =>
            Task.CompletedTask;
    }

    private sealed class NullAuditLogger : IAuditLogger
    {
        public Task LogAsync(AuditEntry entry, CancellationToken ct) => Task.CompletedTask;
    }
}
