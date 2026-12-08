using System.Text.Json;
using Buildy.BuildingBlocks.Application.Caching;
using Buildy.BuildingBlocks.Application.Contracts;
using Buildy.BuildingBlocks.Domain.MultiTenancy;
using Buildy.BuildingBlocks.Domain.Security;
using Buildy.BuildingBlocks.Infrastructure.Events;
using Buildy.BuildingBlocks.SharedKernel.Domain;
using Buildy.Modules.Billing.Application.Contracts;
using Buildy.Modules.Billing.Infrastructure.Persistence;
using Buildy.Modules.Billing.Infrastructure.Services;
using Buildy.Modules.Sites.Application.Abstractions;
using Buildy.Modules.Sites.Application.Content;
using Buildy.Modules.Sites.Application.Contracts;
using Buildy.Modules.Sites.Application.Options;
using Buildy.Modules.Sites.Application.Publishing;
using Buildy.Modules.Sites.Application.UseCases.Engagement;
using Buildy.Modules.Sites.Application.UseCases.Pages;
using Buildy.Modules.Sites.Application.UseCases.PublicSite;
using Buildy.Modules.Sites.Application.UseCases.Websites;
using Buildy.Modules.Sites.Domain.Constants;
using Buildy.Modules.Sites.Domain.Entities;
using Buildy.Modules.Sites.Domain.Errors;
using Buildy.Modules.Sites.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Buildy.Modules.Sites.Persistence.Tests;

/// <summary>
/// Pending T10 coverage (T17B): media isolation, StorageMb and LeadsPerMonth quotas against the real
/// Billing <see cref="PlanLimitService"/> (Free plan: 500 MB, 100 leads a month), public lead capture
/// and WhatsApp validation. The outbox notification of a captured lead is covered by
/// <see cref="SitesLeadNotificationTests"/>, and the WhatsApp snapshot refresh of a published site by
/// <see cref="SitesEngagementTests"/>; they are not repeated here.
/// </summary>
public sealed class SitesT10EngagementTests
{
    private const string FormProps =
        """{"title":"Contacto","fields":[{"name":"email","label":"Correo","type":"email","isRequired":true},{"name":"phone","label":"Teléfono","type":"phone"}]}""";

    // Smallest valid PNG for the signature check; any upload counts as at least 1 MB of quota.
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    private readonly string _sitesDb = Guid.NewGuid().ToString();
    private readonly string _billingDb = Guid.NewGuid().ToString();
    private readonly FakeBlobStorage _blobs = new();
    private readonly ManualClock _clock = new(new DateTimeOffset(2026, 3, 31, 23, 0, 0, TimeSpan.Zero));

    // ---------------------------------------------------------------- media isolation

    [Fact]
    public async Task Another_tenant_cannot_list_read_delete_or_upload_into_media_of_tenant_a()
    {
        var (tenantA, tenantB) = (Guid.NewGuid(), Guid.NewGuid());
        var websiteA = await SeedWebsiteAsync(tenantA, "media-a", publish: false);
        var libraryFile = await UploadAsync(tenantA, websiteId: null);
        var siteFile = await UploadAsync(tenantA, websiteA.Id);
        Assert.True(libraryFile.IsSuccess, libraryFile.Error?.Description);
        Assert.True(siteFile.IsSuccess, siteFile.Error?.Description);

        var asB = new TestTenant(tenantB);
        await using var context = SitesDb(asB);
        var repository = new SitesRepository(context);

        var listed = await new GetMediaFilesHandler(asB, repository).Handle(new GetMediaFilesQuery(null, 1, 20), default);
        var listedForSiteA = await new GetMediaFilesHandler(asB, repository).Handle(new GetMediaFilesQuery(websiteA.Id, 1, 20), default);
        Assert.Empty(listed.Value!.Items);
        Assert.Equal(SiteErrors.WebsiteNotFound, listedForSiteA.Error);

        // By id: the private content route (/api/sites/media/{id}/content) reads through the tenant filter.
        Assert.Null(await repository.GetMediaFileAsync(libraryFile.Value!.Id));
        Assert.Null(await repository.GetMediaFileAsync(siteFile.Value!.Id));
        // A library file is never public, whoever asks.
        Assert.Null(await repository.GetPublicMediaFileAsync(libraryFile.Value.Id));

        var deleted = await DeleteHandler(asB, repository, new UnlimitedPlanLimits()).Handle(
            new DeleteMediaFileCommand(siteFile.Value.Id), default);
        Assert.Equal(SiteErrors.MediaFileNotFound, deleted.Error);
        Assert.Equal(2, _blobs.Count);

        var uploadIntoSiteA = await UploadHandler(asB, repository, new UnlimitedPlanLimits())
            .Handle(UploadCommand(websiteA.Id), default);
        Assert.Equal(SiteErrors.WebsiteNotFound, uploadIntoSiteA.Error);
        Assert.Equal(2, _blobs.Count);

        await using var readA = SitesDb(new TestTenant(tenantA));
        Assert.Equal(2, await readA.MediaFiles.CountAsync());
    }

    [Fact] // B2-1
    public async Task Another_tenant_cannot_reference_media_of_tenant_a_by_url()
    {
        var (tenantA, tenantB) = (Guid.NewGuid(), Guid.NewGuid());
        var websiteA = await SeedWebsiteAsync(tenantA, "owner-a", publish: false);
        var siteFile = await UploadAsync(tenantA, websiteA.Id);
        var websiteB = await SeedWebsiteAsync(tenantB, "borrower-b", publish: false);

        var asB = new TestTenant(tenantB);
        await using var context = SitesDb(asB);
        var repository = new SitesRepository(context);
        var saved = await new SavePageSectionsHandler(asB, repository, new NoPlanLimits()).Handle(
            new SavePageSectionsCommand(
                websiteB.HomePageId,
                [new SectionInput(SectionTypes.Image, "Foto", JsonSerializer.Serialize(new { imageUrl = siteFile.Value!.Url }), null)]),
            default);

        // Expected: the reference is rejected or dropped, so B's site never serves A's file.
        var page = (await repository.GetPageWithSectionsAsync(websiteB.HomePageId))!;
        Assert.True(
            saved.IsFailure || page.Sections.All(section => !section.PropsJson.Contains(siteFile.Value.Id.ToString())),
            "Tenant B saved a section that points to tenant A's media.");
        Assert.Equal(SiteErrors.InvalidMediaReference, saved.Error);
    }

    // ---------------------------------------------------------------- B2-1: media references and public route

    [Fact]
    public async Task Own_media_can_be_used_in_sections_page_seo_and_website_seo()
    {
        var tenantId = Guid.NewGuid();
        var site = await SeedWebsiteAsync(tenantId, "own-media", publish: false);
        var siteFile = (await UploadAsync(tenantId, site.Id)).Value!;
        var libraryFile = (await UploadAsync(tenantId, null)).Value!;
        var tenant = new TestTenant(tenantId);
        await using var context = SitesDb(tenant);
        var repository = new SitesRepository(context);

        var sections = await new SavePageSectionsHandler(tenant, repository, new NoPlanLimits()).Handle(
            new SavePageSectionsCommand(
                site.HomePageId,
                [
                    new SectionInput(SectionTypes.Image, "Sitio", JsonSerializer.Serialize(new { imageUrl = siteFile.Url }), null),
                    new SectionInput(SectionTypes.Image, "Biblioteca", JsonSerializer.Serialize(new { imageUrl = libraryFile.Url }), null)
                ]),
            default);
        var pageSeo = await new UpdatePageHandler(tenant, repository, new NullAuditLogger()).Handle(
            new UpdatePageCommand(site.HomePageId, null, null, null, null, null, null, null, siteFile.Url),
            default);
        var websiteSeo = await new UpdateWebsiteHandler(tenant, repository, new NullAuditLogger()).Handle(
            new UpdateWebsiteCommand(site.Id, null, null, null, JsonSerializer.Serialize(new { ogImage = siteFile.Url }), null, null),
            default);

        Assert.True(sections.IsSuccess, sections.Error?.Description);
        Assert.True(pageSeo.IsSuccess, pageSeo.Error?.Description);
        Assert.True(websiteSeo.IsSuccess, websiteSeo.Error?.Description);
    }

    [Fact]
    public async Task Foreign_or_unknown_media_is_rejected_in_page_seo_website_seo_and_ai_proposals()
    {
        var (tenantA, tenantB) = (Guid.NewGuid(), Guid.NewGuid());
        var siteA = await SeedWebsiteAsync(tenantA, "seo-owner-a", publish: false);
        var foreignUrl = (await UploadAsync(tenantA, siteA.Id)).Value!.Url;
        var siteB = await SeedWebsiteAsync(tenantB, "seo-borrower-b", publish: false);
        var asB = new TestTenant(tenantB);
        await using var context = SitesDb(asB);
        var repository = new SitesRepository(context);

        var pageSeo = await new UpdatePageHandler(asB, repository, new NullAuditLogger()).Handle(
            new UpdatePageCommand(siteB.HomePageId, null, null, null, null, null, null, null, foreignUrl),
            default);
        var websiteSeo = await new UpdateWebsiteHandler(asB, repository, new NullAuditLogger()).Handle(
            new UpdateWebsiteCommand(siteB.Id, null, null, null, JsonSerializer.Serialize(new { ogImage = foreignUrl }), null, null),
            default);
        var unknown = await new UpdatePageHandler(asB, repository, new NullAuditLogger()).Handle(
            new UpdatePageCommand(siteB.HomePageId, null, null, null, null, null, null, null, $"/api/sites/public/media/{Guid.NewGuid()}"),
            default);

        Assert.Equal(SiteErrors.InvalidMediaReference, pageSeo.Error);
        Assert.Equal(SiteErrors.InvalidMediaReference, websiteSeo.Error);
        Assert.Equal(SiteErrors.InvalidMediaReference, unknown.Error);
        var page = await context.Pages.AsNoTracking().SingleAsync(p => p.Id == siteB.HomePageId);
        Assert.Null(page.OgImageUrl);
    }

    [Theory]
    [InlineData("https://api.buildy.test/api/sites/public/media/{0}")]
    [InlineData("/api/sites/public/media/{0}")]
    [InlineData("/API/Sites/Public/Media/{0:N}")]
    [InlineData("/api/sites/public/med%69a/{0}")]
    [InlineData("https://app.buildy.test/api/sites/media/{0}/content")]
    [InlineData("{{\"src\":\"\\/api\\/sites\\/public\\/media\\/{0}\"}}")]
    public void Media_references_are_found_in_every_spelling(string template)
    {
        var id = Guid.NewGuid();

        var found = MediaReferences.FindIds([string.Format(template, id)]);

        Assert.Equal(id, Assert.Single(found));
    }

    [Fact]
    public async Task On_a_site_host_only_media_of_that_sites_tenant_is_served()
    {
        var (tenantA, tenantB) = (Guid.NewGuid(), Guid.NewGuid());
        var siteA = await SeedWebsiteAsync(tenantA, "host-owner-a", publish: true);
        await SeedWebsiteAsync(tenantA, "host-second-a", publish: true);
        await SeedWebsiteAsync(tenantA, "host-draft-a", publish: false);
        await SeedWebsiteAsync(tenantB, "host-borrower-b", publish: true);
        var mediaA = (await UploadAsync(tenantA, siteA.Id)).Value!.Id;

        Assert.NotNull(await PublicMediaAsync("host-owner-a.buildy.test", mediaA));
        Assert.NotNull(await PublicMediaAsync("host-second-a.buildy.test", mediaA)); // same tenant, other site
        Assert.Null(await PublicMediaAsync("host-borrower-b.buildy.test", mediaA)); // B's site cannot show it
        Assert.Null(await PublicMediaAsync("HOST-BORROWER-B.buildy.test:443", mediaA));
        Assert.Null(await PublicMediaAsync("host-draft-a.buildy.test", mediaA)); // unpublished site serves nothing
        Assert.NotNull(await PublicMediaAsync("api.buildy.test", mediaA)); // API origin: editor preview
        Assert.NotNull(await PublicMediaAsync(null, mediaA));
        Assert.Null(await PublicMediaAsync("host-owner-a.buildy.test", Guid.NewGuid()));
    }

    [Fact]
    public async Task A_cached_snapshot_without_tenant_is_resolved_from_the_database()
    {
        // Entries cached before the fix have no TenantId; they must not block the owner's own images.
        var tenantId = Guid.NewGuid();
        var site = await SeedWebsiteAsync(tenantId, "legacy-cache", publish: true);
        var media = (await UploadAsync(tenantId, site.Id)).Value!.Id;
        var cache = new PrefilledCache(PublishedSiteCache.SnapshotKey(site.Id), new CachedSnapshot("{}", "legacy-cache.buildy.test"));

        Assert.NotNull(await PublicMediaAsync("legacy-cache.buildy.test", media, cache));
    }

    [Fact]
    public async Task A_suspended_tenant_serves_no_media_and_takes_no_leads_until_reactivated()
    {
        // SA-03: suspension is read through ITenantStatusReader (Identity), on every host.
        var tenantId = Guid.NewGuid();
        var site = await SeedWebsiteAsync(tenantId, "suspended-site", publish: true);
        var media = (await UploadAsync(tenantId, site.Id)).Value!.Id;
        var status = new FakeTenantStatus();

        Assert.NotNull(await PublicMediaAsync("suspended-site.buildy.test", media, status: status));
        Assert.True((await CaptureAsync(site, Fields("""{"email":"a@example.com"}"""), status: status)).IsSuccess);

        status.Suspended.Add(tenantId);
        Assert.Null(await PublicMediaAsync("suspended-site.buildy.test", media, status: status));
        Assert.Null(await PublicMediaAsync("api.buildy.test", media, status: status)); // editor preview origin too
        var refused = await CaptureAsync(site, Fields("""{"email":"b@example.com"}"""), status: status);
        Assert.Equal(SiteErrors.WebsiteNotFound, refused.Error);

        status.Suspended.Remove(tenantId);
        Assert.NotNull(await PublicMediaAsync("suspended-site.buildy.test", media, status: status));
        Assert.True((await CaptureAsync(site, Fields("""{"email":"c@example.com"}"""), status: status)).IsSuccess);
    }

    private async Task<PublicMediaResult?> PublicMediaAsync(
        string? host,
        Guid mediaId,
        ICacheService? cache = null,
        ITenantStatusReader? status = null)
    {
        await using var context = SitesDb(new TestTenant(null));
        return await new GetPublicMediaHandler(new SitesRepository(context), new SitesOptions { BaseDomain = "buildy.test" }, cache, status)
            .Handle(new GetPublicMediaQuery(host, mediaId), default);
    }

    internal sealed class FakeTenantStatus : ITenantStatusReader
    {
        public HashSet<Guid> Suspended { get; } = [];

        public Task<bool> IsSuspendedAsync(Guid tenantId, CancellationToken ct = default) =>
            Task.FromResult(Suspended.Contains(tenantId));
    }

    private sealed class PrefilledCache(string key, object value) : ICacheService
    {
        public async Task<T> GetOrCreateAsync<T>(string cacheKey, Func<CancellationToken, ValueTask<T>> factory, CacheOptions? options = null, IEnumerable<string>? tags = null, CancellationToken ct = default) =>
            cacheKey == key ? (T)value : await factory(ct);

        public Task RemoveAsync(string cacheKey, CancellationToken ct = default) => Task.CompletedTask;

        public Task RemoveByTagAsync(string tag, CancellationToken ct = default) => Task.CompletedTask;
    }

    // ---------------------------------------------------------------- StorageMb

    [Fact]
    public async Task Upload_over_the_storage_quota_is_rejected_and_deleting_frees_the_space()
    {
        var tenantId = Guid.NewGuid();
        await PreloadUsageAsync(tenantId, PlanLimit.StorageMb, 499);

        var first = await UploadWithBillingAsync(tenantId);
        Assert.True(first.IsSuccess, first.Error?.Description);
        Assert.Equal(500, await CurrentUsageAsync(tenantId, PlanLimit.StorageMb));

        var overQuota = await UploadWithBillingAsync(tenantId);
        Assert.Equal("Sites.PlanLimitExceeded", overQuota.Error!.Code);
        Assert.Equal(1, _blobs.Count);
        Assert.Equal(1, await CountMediaAsync(tenantId));
        Assert.Equal(500, await CurrentUsageAsync(tenantId, PlanLimit.StorageMb));

        var tenant = new TestTenant(tenantId);
        await using (var sites = SitesDb(tenant))
        await using (var billing = BillingDb(tenant))
        {
            var deleted = await DeleteHandler(tenant, new SitesRepository(sites), Limits(billing, tenant))
                .Handle(new DeleteMediaFileCommand(first.Value!.Id), default);
            Assert.True(deleted.IsSuccess, deleted.Error?.Description);
        }

        Assert.Equal(0, _blobs.Count);
        Assert.Equal(499, await CurrentUsageAsync(tenantId, PlanLimit.StorageMb));
        var afterDelete = await UploadWithBillingAsync(tenantId);
        Assert.True(afterDelete.IsSuccess, afterDelete.Error?.Description);
    }

    [Fact]
    public async Task Quota_lost_between_check_and_registration_leaves_no_blob_and_no_record()
    {
        // Two uploads raced: the check passed, the registration finds the quota already used.
        var tenantId = Guid.NewGuid();
        var tenant = new TestTenant(tenantId);
        await using var sites = SitesDb(tenant);

        await Assert.ThrowsAsync<PlanLimitExceededException>(() =>
            UploadHandler(tenant, new SitesRepository(sites), new RegistrationFailsPlanLimits())
                .Handle(UploadCommand(null), default));

        Assert.Equal(0, _blobs.Count);
        Assert.Equal(0, await CountMediaAsync(tenantId));
    }

    // ---------------------------------------------------------------- LeadsPerMonth

    [Fact]
    public async Task Lead_over_the_monthly_quota_is_rejected_and_accepted_again_next_month()
    {
        var tenantId = Guid.NewGuid();
        var site = await SeedWebsiteAsync(tenantId, "leads-quota", publish: true);
        await PreloadUsageAsync(tenantId, PlanLimit.LeadsPerMonth, 99);

        var hundredth = await CaptureWithBillingAsync(site, "uno@example.com");
        Assert.True(hundredth.IsSuccess, hundredth.Error?.Description);

        var overQuota = await CaptureWithBillingAsync(site, "dos@example.com");
        Assert.Equal("Sites.PlanLimitExceeded", overQuota.Error!.Code);
        Assert.Contains("LeadsPerMonth", overQuota.Error.Description);
        Assert.Equal(1, await CountLeadsAsync(tenantId));

        _clock.Now = new DateTimeOffset(2026, 4, 1, 0, 0, 1, TimeSpan.Zero);
        var nextMonth = await CaptureWithBillingAsync(site, "tres@example.com");
        Assert.True(nextMonth.IsSuccess, nextMonth.Error?.Description);
        Assert.Equal(2, await CountLeadsAsync(tenantId));
        Assert.Equal(1, await CurrentUsageAsync(tenantId, PlanLimit.LeadsPerMonth));
    }

    // ---------------------------------------------------------------- public lead capture

    public static TheoryData<string> InvalidSubmissions => new()
    {
        """{}""",                                                         // required email missing
        """{"email":"   "}""",                                            // required email blank
        """{"email":"cliente@example.com","phone":"12"}""",               // phone under 7 digits
        """{"email":"cliente@example.com","phone":"1234567890123456"}""", // phone over 15 digits
        """{"email":"cliente@example.com","company":"ACME"}""",           // field not in the form
        """{"email":{"nested":true}}""",                                  // not a scalar
        $$"""{"email":"cliente@example.com","phone":"{{new string('9', 2001)}}"}""" // over 2000 characters
    };

    [Theory]
    [MemberData(nameof(InvalidSubmissions))]
    public async Task Public_capture_validates_the_submitted_fields(string data)
    {
        var tenantId = Guid.NewGuid();
        var site = await SeedWebsiteAsync(tenantId, "validation", publish: true);

        var result = await CaptureAsync(site, Fields(data));

        Assert.Equal(SiteErrors.InvalidLeadSubmission, result.Error);
        Assert.Equal(0, await CountLeadsAsync(tenantId));
    }

    [Fact]
    public async Task Public_capture_keeps_valid_optional_fields_normalized()
    {
        var tenantId = Guid.NewGuid();
        var site = await SeedWebsiteAsync(tenantId, "normalized", publish: true);

        var result = await CaptureAsync(site, Fields("""{"email":"  cliente@example.com ","phone":"+51 (999) 888-777"}"""));

        Assert.True(result.IsSuccess, result.Error?.Description);
        Assert.Equal("cliente@example.com", result.Value!.Data.GetProperty("email").GetString());
        Assert.Equal("+51 (999) 888-777", result.Value.Data.GetProperty("phone").GetString());
    }

    [Fact]
    public async Task A_lead_always_lands_in_the_tenant_of_the_site_it_was_posted_to()
    {
        var (tenantA, tenantB) = (Guid.NewGuid(), Guid.NewGuid());
        var siteA = await SeedWebsiteAsync(tenantA, "site-a", publish: true);
        var siteB = await SeedWebsiteAsync(tenantB, "site-b", publish: true);
        var email = Fields("""{"email":"cliente@example.com"}""");

        // Anonymous visitor on site B: the lead and the tenant context are B's.
        var anonymous = new TestTenant(null);
        var toB = await CaptureAsync(siteB, email, anonymous);
        Assert.True(toB.IsSuccess, toB.Error?.Description);
        Assert.Equal(tenantB, anonymous.CurrentId);

        // Site A's id with site B's form: the form must belong to the posted site.
        var mixed = await CaptureAsync(siteA with { FormId = siteB.FormId }, email);
        Assert.Equal(SiteErrors.InvalidLeadSubmission, mixed.Error);

        // A signed-in user of tenant A posting to site B never writes into A, nor into B under A's context.
        var signedInA = await CaptureAsync(siteB, email, new TestTenant(tenantA));
        Assert.Equal(SiteErrors.WebsiteNotFound, signedInA.Error);

        // An unpublished site takes no leads.
        var draft = await SeedWebsiteAsync(tenantA, "draft-a", publish: false);
        var toDraft = await CaptureAsync(draft, email);
        Assert.Equal(SiteErrors.WebsiteNotFound, toDraft.Error);

        Assert.Equal(0, await CountLeadsAsync(tenantA));
        Assert.Equal(1, await CountLeadsAsync(tenantB));
        await using var readB = SitesDb(new TestTenant(tenantB));
        Assert.Equal(siteB.Id, (await readB.Leads.SingleAsync()).WebsiteId);
    }

    // ---------------------------------------------------------------- WhatsApp

    public static TheoryData<string, string?, string?, string?, string> InvalidWhatsApp => new()
    {
        { "   ", null, null, null, "A WhatsApp phone number is required." },
        { "+51 999 abc", null, null, null, "Enter a valid WhatsApp phone number." },
        { "1234567", null, null, null, "WhatsApp phone numbers must contain 8 to 15 digits." },
        { "1234567890123456", null, null, null, "WhatsApp phone numbers must contain 8 to 15 digits." },
        { "+51 999 888 777", null, null, "top-center", "The WhatsApp button position is not supported." },
        { "+51 999 888 777", new string('a', 501), null, null, "WhatsApp button text or message is too long." },
        { "+51 999 888 777", null, new string('a', 51), null, "WhatsApp button text or message is too long." },
        { "+51 999 888 777", null, "   ", null, "WhatsApp button text or message is too long." }
    };

    [Theory]
    [MemberData(nameof(InvalidWhatsApp))]
    public async Task WhatsApp_rejects_invalid_numbers_messages_and_positions(
        string phone, string? message, string? buttonText, string? position, string expectedError)
    {
        var tenantId = Guid.NewGuid();
        var site = await SeedWebsiteAsync(tenantId, "whatsapp-invalid", publish: true);
        var tenant = new TestTenant(tenantId);
        await using var context = SitesDb(tenant);

        var result = await new UpdateWhatsAppConfigHandler(tenant, new SitesRepository(context), new NullAuditLogger())
            .Handle(new UpdateWhatsAppConfigCommand(site.Id, new UpdateWhatsAppConfigRequest
            {
                PhoneNumber = phone,
                DefaultMessage = message,
                ButtonText = buttonText,
                Position = position,
                IsActive = true
            }), default);

        Assert.Equal(SiteErrors.Validation(expectedError), result.Error);
        var stored = await context.Websites.AsNoTracking().SingleAsync(website => website.Id == site.Id);
        Assert.Equal("{}", stored.WhatsAppJson);
        Assert.DoesNotContain("\"isActive\":true", stored.PublishedSnapshotJson);
    }

    [Fact]
    public async Task WhatsApp_on_a_draft_site_creates_no_snapshot_and_other_tenants_cannot_change_it()
    {
        var (tenantId, otherTenant) = (Guid.NewGuid(), Guid.NewGuid());
        var site = await SeedWebsiteAsync(tenantId, "whatsapp-draft", publish: false);
        var request = new UpdateWhatsAppConfigRequest { PhoneNumber = "+51 999 888 777", DefaultMessage = "Hola", IsActive = true };

        var other = new TestTenant(otherTenant);
        await using (var otherContext = SitesDb(other))
        {
            var foreign = await new UpdateWhatsAppConfigHandler(other, new SitesRepository(otherContext), new NullAuditLogger())
                .Handle(new UpdateWhatsAppConfigCommand(site.Id, request), default);
            Assert.Equal(SiteErrors.WebsiteNotFound, foreign.Error);
        }

        var owner = new TestTenant(tenantId);
        await using var context = SitesDb(owner);
        var updated = await new UpdateWhatsAppConfigHandler(owner, new SitesRepository(context), new NullAuditLogger())
            .Handle(new UpdateWhatsAppConfigCommand(site.Id, request), default);

        Assert.True(updated.IsSuccess, updated.Error?.Description);
        Assert.Equal("51999888777", updated.Value!.PhoneNumber);
        Assert.Equal("Hola", updated.Value.DefaultMessage);
        var stored = await context.Websites.AsNoTracking().SingleAsync(website => website.Id == site.Id);
        Assert.Contains("51999888777", stored.WhatsAppJson);
        Assert.Null(stored.PublishedSnapshotJson);
    }

    // ---------------------------------------------------------------- helpers

    private sealed record SeededSite(Guid Id, Guid HomePageId, Guid FormId);

    private async Task<SeededSite> SeedWebsiteAsync(Guid tenantId, string slug, bool publish)
    {
        await using var context = SitesDb(new TestTenant(tenantId));
        var website = Website.Create(tenantId, slug, slug).Value!;
        var page = website.AddPage("Inicio", string.Empty, isHome: true).Value!;
        var form = page.AddSection(SectionTypes.Form, "Contacto", FormProps);
        if (publish)
        {
            var published = website.Publish("buildy.test", PublishedSiteSnapshot.From(website, _clock.GetUtcNow()).ToJson());
            Assert.True(published.IsSuccess, published.Error?.Description);
        }

        context.Websites.Add(website);
        await context.SaveChangesAsync();
        return new SeededSite(website.Id, page.Id, form.Id);
    }

    private async Task<Result<MediaFileDto>> UploadAsync(Guid tenantId, Guid? websiteId)
    {
        var tenant = new TestTenant(tenantId);
        await using var context = SitesDb(tenant);
        return await UploadHandler(tenant, new SitesRepository(context), new UnlimitedPlanLimits())
            .Handle(UploadCommand(websiteId), default);
    }

    private async Task<Result<MediaFileDto>> UploadWithBillingAsync(Guid tenantId)
    {
        var tenant = new TestTenant(tenantId);
        await using var sites = SitesDb(tenant);
        await using var billing = BillingDb(tenant);
        return await UploadHandler(tenant, new SitesRepository(sites), Limits(billing, tenant))
            .Handle(UploadCommand(null), default);
    }

    private async Task<Result<LeadDto>> CaptureWithBillingAsync(SeededSite site, string email)
    {
        // Anonymous request: the handler resolves the tenant from the site, then checks its quota.
        var tenant = new TestTenant(null);
        await using var billing = BillingDb(tenant);
        return await CaptureAsync(
            site,
            Fields($$"""{"email":"{{email}}"}"""),
            tenant,
            Limits(billing, tenant));
    }

    private async Task<Result<LeadDto>> CaptureAsync(
        SeededSite site,
        IReadOnlyDictionary<string, JsonElement> data,
        TestTenant? tenant = null,
        IPlanLimitService? limits = null,
        ITenantStatusReader? status = null)
    {
        tenant ??= new TestTenant(null);
        await using var context = SitesDb(tenant);
        return await new CapturePublicLeadHandler(
                tenant,
                tenant,
                new SitesRepository(context),
                limits ?? new UnlimitedPlanLimits(),
                new NullAuditLogger(),
                _clock,
                status)
            .Handle(new CapturePublicLeadCommand(site.Id, site.HomePageId, site.FormId, data), default);
    }

    private async Task PreloadUsageAsync(Guid tenantId, PlanLimit limit, int amount)
    {
        var tenant = new TestTenant(tenantId);
        await using var billing = BillingDb(tenant);
        await Limits(billing, tenant).RegisterUsageAsync(limit, amount);
    }

    private async Task<int> CurrentUsageAsync(Guid tenantId, PlanLimit limit)
    {
        var tenant = new TestTenant(tenantId);
        await using var billing = BillingDb(tenant);
        return (await Limits(billing, tenant).CheckAsync(limit, 0)).Current;
    }

    private async Task<int> CountMediaAsync(Guid tenantId)
    {
        await using var context = SitesDb(new TestTenant(tenantId));
        return await context.MediaFiles.CountAsync();
    }

    private async Task<int> CountLeadsAsync(Guid tenantId)
    {
        await using var context = SitesDb(new TestTenant(tenantId));
        return await context.Leads.CountAsync();
    }

    private UploadMediaFileHandler UploadHandler(TestTenant tenant, ISitesRepository repository, IPlanLimitService limits) =>
        new(tenant, new TestUser(), repository, _blobs, limits, new NullAuditLogger(), new SitesOptions());

    private DeleteMediaFileHandler DeleteHandler(TestTenant tenant, ISitesRepository repository, IPlanLimitService limits) =>
        new(tenant, repository, _blobs, limits, new NullAuditLogger());

    private static UploadMediaFileCommand UploadCommand(Guid? websiteId) =>
        new(websiteId, "foto.png", "image/png", null, "https://app.buildy.test", Png);

    private static Dictionary<string, JsonElement> Fields(string json) =>
        JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(json)!;

    private PlanLimitService Limits(BillingDbContext billing, TestTenant tenant) => new(billing, tenant, _clock);

    private SitesTestDbContext SitesDb(ICurrentTenant tenant) =>
        new(new DbContextOptionsBuilder<SitesTestDbContext>().UseInMemoryDatabase(_sitesDb).Options, tenant);

    private BillingDbContext BillingDb(TestTenant tenant)
    {
        var context = new BillingDbContext(
            new DbContextOptionsBuilder<BillingDbContext>().UseInMemoryDatabase(_billingDb).Options,
            tenant,
            EmptyDomainEventDispatcher.Instance);
        context.Database.EnsureCreated(); // seeds the built-in plans once per database
        return context;
    }

    /// <summary>One tenant object for Sites and Billing, set by the capture handler for anonymous requests.</summary>
    private sealed class TestTenant(Guid? tenantId) : ICurrentTenant, ITenantContextSetter, ITenantContext
    {
        public Guid? CurrentId { get; private set; } = tenantId;

        Guid? ICurrentTenant.TenantId => CurrentId;

        Guid ITenantContext.TenantId => CurrentId ?? Guid.Empty;

        public bool IsResolved => CurrentId is not null;

        public void Set(Guid id)
        {
            if (id == Guid.Empty || (CurrentId is Guid current && current != id))
            {
                throw new InvalidOperationException("The tenant context is invalid.");
            }

            CurrentId = id;
        }
    }

    private sealed class ManualClock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;

        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class FakeBlobStorage : ISitesBlobStorage
    {
        private readonly Dictionary<string, byte[]> _blobs = new(StringComparer.Ordinal);

        public int Count => _blobs.Count;

        public Task UploadAsync(string blobPath, string contentType, byte[] content, CancellationToken cancellationToken)
        {
            _blobs[blobPath] = content;
            return Task.CompletedTask;
        }

        public Task<Stream> OpenReadAsync(string blobPath, CancellationToken cancellationToken) =>
            Task.FromResult<Stream>(new MemoryStream(_blobs[blobPath]));

        public Task DeleteAsync(string blobPath, CancellationToken cancellationToken)
        {
            _blobs.Remove(blobPath);
            return Task.CompletedTask;
        }
    }

    private sealed class TestUser : ICurrentUser
    {
        public Guid UserId { get; } = Guid.NewGuid();

        public IReadOnlyCollection<string> Roles { get; } = [];

        public bool HasPermission(string permission) => true;
    }

    private sealed class UnlimitedPlanLimits : IPlanLimitService
    {
        public Task<PlanCheckResult> CheckAsync(PlanLimit limit, int requested = 1, CancellationToken ct = default) =>
            Task.FromResult(new PlanCheckResult(true, limit, 0, int.MaxValue, null));

        public Task RegisterUsageAsync(PlanLimit limit, int amount, CancellationToken ct = default) => Task.CompletedTask;
    }

    private sealed class RegistrationFailsPlanLimits : IPlanLimitService
    {
        public Task<PlanCheckResult> CheckAsync(PlanLimit limit, int requested = 1, CancellationToken ct = default) =>
            Task.FromResult(new PlanCheckResult(true, limit, 499, 500, null));

        public Task RegisterUsageAsync(PlanLimit limit, int amount, CancellationToken ct = default) =>
            throw new PlanLimitExceededException(new PlanCheckResult(false, limit, 500, 500, "The StorageMb limit has been reached."));
    }

    private sealed class NullAuditLogger : IAuditLogger
    {
        public Task LogAsync(AuditEntry entry, CancellationToken ct) => Task.CompletedTask;
    }
}
