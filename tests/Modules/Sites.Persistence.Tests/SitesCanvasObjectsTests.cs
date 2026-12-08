using System.Text.Json;
using System.Text.Json.Nodes;
using Buildy.BuildingBlocks.Application.Contracts;
using Buildy.BuildingBlocks.Domain.MultiTenancy;
using Buildy.BuildingBlocks.Domain.Security;
using Buildy.BuildingBlocks.Infrastructure.Events;
using Buildy.Modules.Billing.Application.Contracts;
using Buildy.Modules.Billing.Infrastructure.Persistence;
using Buildy.Modules.Billing.Infrastructure.Services;
using Buildy.BuildingBlocks.SharedKernel.Domain;
using Buildy.Modules.Sites.Application.Content;
using Buildy.Modules.Sites.Application.Contracts;
using Buildy.Modules.Sites.Application.Publishing;
using Buildy.Modules.Sites.Application.UseCases.Pages;
using Buildy.Modules.Sites.Application.UseCases.Websites;
using Buildy.Modules.Sites.Domain.Constants;
using Buildy.Modules.Sites.Domain.Entities;
using Buildy.Modules.Sites.Domain.Errors;
using Buildy.Modules.Sites.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Buildy.Modules.Sites.Persistence.Tests;

/// <summary>
/// Canvas (Stencils) objects: server-side validation, persistence through the existing save flow,
/// publication, tenant isolation and the ObjectsPerWebsite quota against the real Billing
/// <see cref="PlanLimitService"/> (Free plan: 400 objects per website).
/// </summary>
public sealed class SitesCanvasObjectsTests
{
    private const int FreeLimit = 400;

    private readonly string _sitesDb = Guid.NewGuid().ToString();
    private readonly string _billingDb = Guid.NewGuid().ToString();

    // ---------------------------------------------------------------- validation

    [Fact]
    public void Canvas_props_are_rebuilt_with_allowed_keys_and_sanitized_values()
    {
        var id = Guid.NewGuid();
        var json = Canvas(
            new JsonObject
            {
                ["id"] = id.ToString(),
                ["type"] = "link",
                ["x"] = 10.123,
                ["y"] = 20,
                ["width"] = 200,
                ["height"] = 40,
                ["text"] = "<b>Hola</b><script>alert(1)</script>",
                ["href"] = "javascript:alert(1)",
                ["fill"] = "#FFAA00",
                ["onclick"] = "alert(1)",
                ["style"] = "position:fixed"
            });

        Assert.True(CanvasContent.TryNormalize(json, out var normalized, out var count, out var error), error);

        Assert.Equal(1, count);
        var obj = JsonNode.Parse(normalized)!["objects"]![0]!.AsObject();
        Assert.Equal(id.ToString(), obj["id"]!.GetValue<string>());
        Assert.Equal("Hola", obj["text"]!.GetValue<string>());
        Assert.Null(obj["href"]); // unsafe scheme dropped
        Assert.Equal("#ffaa00", obj["fill"]!.GetValue<string>());
        Assert.Equal(10.12, obj["x"]!.GetValue<double>());
        Assert.False(obj.ContainsKey("onclick"));
        Assert.False(obj.ContainsKey("style"));
    }

    public static TheoryData<string, string> InvalidObjects => new()
    {
        { "unsupported type", """{"id":"ID","type":"iframe","x":0,"y":0,"width":10,"height":10}""" },
        { "outside the canvas", """{"id":"ID","type":"rectangle","x":1150,"y":0,"width":100,"height":10}""" },
        { "negative position", """{"id":"ID","type":"rectangle","x":-5,"y":0,"width":100,"height":10}""" },
        { "too small", """{"id":"ID","type":"rectangle","x":0,"y":0,"width":1,"height":10}""" },
        { "missing id", """{"type":"rectangle","x":0,"y":0,"width":10,"height":10}""" },
        { "not a guid", """{"id":"abc","type":"rectangle","x":0,"y":0,"width":10,"height":10}""" },
        { "css in a color", """{"id":"ID","type":"rectangle","x":0,"y":0,"width":10,"height":10,"fill":"red;position:fixed"}""" },
        { "opacity out of range", """{"id":"ID","type":"rectangle","x":0,"y":0,"width":10,"height":10,"opacity":2}""" },
        { "rotation out of range", """{"id":"ID","type":"rectangle","x":0,"y":0,"width":10,"height":10,"rotation":720}""" },
        { "number as text", """{"id":"ID","type":"rectangle","x":"0","y":0,"width":10,"height":10}""" }
    };

    [Theory]
    [MemberData(nameof(InvalidObjects))]
    public void Invalid_objects_are_rejected(string reason, string objectJson)
    {
        var json = $$"""{"width":1200,"height":600,"objects":[{{objectJson.Replace("ID", Guid.NewGuid().ToString())}}]}""";

        Assert.False(CanvasContent.TryNormalize(json, out _, out _, out var error), reason);
        Assert.StartsWith("Canvas object 1:", error);
    }

    [Fact]
    public void Duplicated_ids_and_oversized_canvases_are_rejected()
    {
        var id = Guid.NewGuid();
        Assert.False(CanvasContent.TryNormalize(Canvas(Rect(id), Rect(id)), out _, out _, out var duplicated));
        Assert.Contains("duplicated id", duplicated);

        Assert.False(CanvasContent.TryNormalize("""{"width":5000,"height":600}""", out _, out _, out _));
        Assert.False(CanvasContent.TryNormalize("""[1,2]""", out _, out _, out _));
    }

    [Fact]
    public async Task Invalid_canvas_is_rejected_by_the_save_and_nothing_is_stored()
    {
        var tenantId = Guid.NewGuid();
        var site = await SeedWebsiteAsync(tenantId);

        var result = await SaveAsync(tenantId, site.HomePageId, """{"objects":[{"type":"iframe"}]}""");

        Assert.Equal("Sites.InvalidCanvasContent", result.Error!.Code);
        Assert.Equal(0, await StoredObjectsAsync(tenantId, site.Id));
        Assert.Equal(0, await UsageCounterAsync(tenantId, site.Id));
    }

    // ---------------------------------------------------------------- add, move, delete, persist

    [Fact]
    public async Task Objects_are_added_moved_and_deleted_and_the_usage_follows_the_saved_content()
    {
        var tenantId = Guid.NewGuid();
        var site = await SeedWebsiteAsync(tenantId);
        var (a, b, c) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());

        var added = await SaveAsync(tenantId, site.HomePageId, Canvas(Rect(a), Rect(b), Rect(c)));
        Assert.True(added.IsSuccess, added.Error?.Description);
        Assert.Equal(3, await UsageCounterAsync(tenantId, site.Id));

        var moved = await SaveAsync(tenantId, site.HomePageId, Canvas(Rect(a, x: 300, y: 120), Rect(b), Rect(c)));
        Assert.True(moved.IsSuccess, moved.Error?.Description);
        var stored = await StoredCanvasAsync(tenantId, site.HomePageId);
        var first = stored.Objects.Single(o => o.Id == a);
        Assert.Equal((300d, 120d), (first.X, first.Y));
        Assert.Equal(3, await UsageCounterAsync(tenantId, site.Id));

        var deleted = await SaveAsync(tenantId, site.HomePageId, Canvas(Rect(a, x: 300, y: 120), Rect(c)));
        Assert.True(deleted.IsSuccess, deleted.Error?.Description);
        Assert.Equal(2, await StoredObjectsAsync(tenantId, site.Id));
        Assert.Equal(2, await UsageCounterAsync(tenantId, site.Id));

        var usage = await UsageAsync(tenantId, site.Id);
        Assert.Equal(new CanvasObjectUsageDto(site.Id, 2, FreeLimit, "Free", CanAdd: true), usage.Value);
    }

    [Fact]
    public async Task Objects_of_every_page_count_against_the_same_website_limit()
    {
        var tenantId = Guid.NewGuid();
        var site = await SeedWebsiteAsync(tenantId);

        Assert.True((await SaveAsync(tenantId, site.HomePageId, Canvas(Rects(300)))).IsSuccess);

        var overLimit = await SaveAsync(tenantId, site.SecondPageId, Canvas(Rects(101)));
        Assert.Equal("Sites.PlanLimitExceeded", overLimit.Error!.Code);
        Assert.Contains("400", overLimit.Error.Description);

        var atLimit = await SaveAsync(tenantId, site.SecondPageId, Canvas(Rects(100)));
        Assert.True(atLimit.IsSuccess, atLimit.Error?.Description);
        Assert.Equal(FreeLimit, await StoredObjectsAsync(tenantId, site.Id));

        var usage = await UsageAsync(tenantId, site.Id);
        Assert.Equal(FreeLimit, usage.Value!.Current);
        Assert.False(usage.Value.CanAdd);
    }

    // ---------------------------------------------------------------- quota

    [Fact]
    public async Task Exceeding_the_quota_is_rejected_and_deleting_an_object_frees_a_slot()
    {
        var tenantId = Guid.NewGuid();
        var site = await SeedWebsiteAsync(tenantId);
        var objects = Rects(FreeLimit);

        Assert.True((await SaveAsync(tenantId, site.HomePageId, Canvas(objects))).IsSuccess);

        var oneMore = await SaveAsync(tenantId, site.HomePageId, Canvas([.. objects, Rect(Guid.NewGuid())]));
        Assert.Equal("Sites.PlanLimitExceeded", oneMore.Error!.Code);
        Assert.Equal(FreeLimit, await StoredObjectsAsync(tenantId, site.Id));
        Assert.Equal(FreeLimit, await UsageCounterAsync(tenantId, site.Id));

        var withoutOne = objects.Skip(1).ToArray();
        Assert.True((await SaveAsync(tenantId, site.HomePageId, Canvas(withoutOne))).IsSuccess);
        Assert.Equal(FreeLimit - 1, await UsageCounterAsync(tenantId, site.Id));

        var replaced = await SaveAsync(tenantId, site.HomePageId, Canvas([.. withoutOne, Rect(Guid.NewGuid())]));
        Assert.True(replaced.IsSuccess, replaced.Error?.Description);
        Assert.Equal(FreeLimit, await UsageCounterAsync(tenantId, site.Id));
    }

    [Fact]
    public async Task A_website_over_the_limit_after_a_plan_change_can_be_edited_and_cleaned_but_not_grown()
    {
        var tenantId = Guid.NewGuid();
        // 450 objects saved while the tenant was on a bigger plan; now it is on Free (400).
        var objects = Rects(450);
        var site = await SeedWebsiteAsync(tenantId, Canvas(objects));
        await PreloadUsageAsync(tenantId, site.Id, 450);

        var usage = await UsageAsync(tenantId, site.Id);
        Assert.Equal((450, false), (usage.Value!.Current, usage.Value.CanAdd));

        var edited = objects.Select((o, i) => i == 0 ? Rect(Guid.Parse(o["id"]!.GetValue<string>()), x: 500) : o).ToArray();
        Assert.True((await SaveAsync(tenantId, site.HomePageId, Canvas(edited))).IsSuccess, "moving an object must be allowed");

        var cleaned = edited.Skip(10).ToArray();
        Assert.True((await SaveAsync(tenantId, site.HomePageId, Canvas(cleaned))).IsSuccess, "deleting must be allowed");
        Assert.Equal(440, await UsageCounterAsync(tenantId, site.Id));

        var grown = await SaveAsync(tenantId, site.HomePageId, Canvas([.. cleaned, Rect(Guid.NewGuid())]));
        Assert.Equal("Sites.PlanLimitExceeded", grown.Error!.Code);
        Assert.Equal(440, await StoredObjectsAsync(tenantId, site.Id));
    }

    [Fact]
    public async Task A_save_that_loses_the_reservation_to_a_concurrent_save_is_rejected_and_stores_nothing()
    {
        var tenantId = Guid.NewGuid();
        var site = await SeedWebsiteAsync(tenantId);
        var tenant = new TestTenant(tenantId);
        await using var context = SitesDb(tenant);

        // The check still sees free slots, but the serializable reservation in Billing fails because
        // another save took them in between.
        var result = await new SavePageSectionsHandler(tenant, new SitesRepository(context), new ReservationLostPlanLimits())
            .Handle(Command(site.HomePageId, Canvas(Rects(3))), default);

        Assert.Equal("Sites.PlanLimitExceeded", result.Error!.Code);
        Assert.Equal(0, await StoredObjectsAsync(tenantId, site.Id));
    }

    [Fact]
    public async Task Deleting_a_website_releases_its_objects()
    {
        var tenantId = Guid.NewGuid();
        var site = await SeedWebsiteAsync(tenantId);
        Assert.True((await SaveAsync(tenantId, site.HomePageId, Canvas(Rects(25)))).IsSuccess);

        var tenant = new TestTenant(tenantId);
        await using (var context = SitesDb(tenant))
        await using (var billing = BillingDb(tenant))
        {
            var deleted = await new DeleteWebsiteHandler(tenant, new SitesRepository(context), Limits(billing, tenant), new NullAuditLogger())
                .Handle(new DeleteWebsiteCommand(site.Id), default);
            Assert.True(deleted.IsSuccess, deleted.Error?.Description);
        }

        Assert.Equal(0, await UsageCounterAsync(tenantId, site.Id));
    }

    [Fact]
    public async Task Duplicating_a_website_reserves_its_objects_for_the_copy()
    {
        var tenantId = Guid.NewGuid();
        var site = await SeedWebsiteAsync(tenantId, Canvas(Rects(7)));
        var limits = new RecordingPlanLimits();
        var tenant = new TestTenant(tenantId);
        await using var context = SitesDb(tenant);

        var copy = await new DuplicateWebsiteHandler(tenant, new SitesRepository(context), limits, new NullAuditLogger())
            .Handle(new DuplicateWebsiteCommand(site.Id, "Copia", "copia-" + Guid.NewGuid().ToString("N")[..8]), default);

        Assert.True(copy.IsSuccess, copy.Error?.Description);
        Assert.Contains((PlanLimit.ObjectsPerWebsite, copy.Value!.Id.ToString(), 7), limits.Registered);
    }

    // ---------------------------------------------------------------- tenant isolation

    [Fact]
    public async Task Another_tenant_cannot_read_the_usage_or_save_objects_into_a_page_of_tenant_a()
    {
        var (tenantA, tenantB) = (Guid.NewGuid(), Guid.NewGuid());
        var site = await SeedWebsiteAsync(tenantA, Canvas(Rects(2)));
        await PreloadUsageAsync(tenantA, site.Id, 2);

        Assert.Equal(SiteErrors.WebsiteNotFound, (await UsageAsync(tenantB, site.Id)).Error);
        var saved = await SaveAsync(tenantB, site.HomePageId, Canvas(Rects(5)));
        Assert.Equal(SiteErrors.PageNotFound, saved.Error);

        Assert.Equal(2, await StoredObjectsAsync(tenantA, site.Id));
        Assert.Equal(2, await UsageCounterAsync(tenantA, site.Id));
        Assert.Equal(0, await UsageCounterAsync(tenantB, site.Id));
    }

    // ---------------------------------------------------------------- publication

    [Fact]
    public async Task Published_canvas_keeps_the_objects_and_renders_fixed_semantic_markup()
    {
        var tenantId = Guid.NewGuid();
        var site = await SeedWebsiteAsync(tenantId);
        var canvas = Canvas(
            Obj("heading", "Titulo <b>seguro</b>", x: 40, y: 10),
            Obj("button", "Reservar", x: 40, y: 100, extra: o => o["href"] = "https://example.com/reservar"),
            Obj("link", "Malo", x: 40, y: 160, extra: o => o["href"] = "javascript:alert(1)"),
            Obj("select", "Servicio", x: 40, y: 220, extra: o => o["options"] = new JsonArray("Baño", "Consulta")),
            Obj("checkbox", "Acepto", x: 40, y: 280, extra: o => o["checked"] = true),
            Obj("text-input", "Tu nombre", x: 40, y: 340),
            Obj("rectangle", null, x: 600, y: 10, extra: o => o["fill"] = "#22c55e"));
        Assert.True((await SaveAsync(tenantId, site.HomePageId, canvas)).IsSuccess);

        await using var context = SitesDb(new TestTenant(tenantId));
        var website = await new SitesRepository(context).GetWebsiteWithPagesAsync(site.Id);
        var snapshot = PublishedSiteSnapshot.FromJson(PublishedSiteSnapshot.From(website!, DateTimeOffset.UtcNow).ToJson())!;
        var html = PublishedSiteRenderer.RenderPage(snapshot, snapshot.Pages[0], "canvas.buildy.test");

        Assert.Equal(7, CanvasContent.Read(snapshot.Pages[0].Sections.Single(s => s.Type == SectionTypes.Canvas).Props).Objects.Count);
        Assert.Contains("<h2 class=\"co co-heading\"", html);
        Assert.Contains(">Titulo seguro</h2>", html);
        Assert.Contains("href=\"https://example.com/reservar\"", html);
        Assert.Contains("<span class=\"co co-link\"", html); // unsafe link rendered as text
        Assert.DoesNotContain("javascript:", html);
        Assert.Contains("<option>Baño</option>", html);
        Assert.Contains("<input type=\"checkbox\" checked>", html);
        Assert.Contains("aria-label=\"Tu nombre\"", html);
        Assert.Contains("background:#22c55e", html);
        Assert.Contains("aspect-ratio:1200/600", html);
        Assert.Contains("@media(max-width:640px){.cv{", html);
        Assert.DoesNotContain("<script", html);
    }

    [Fact]
    public async Task Existing_sections_and_sites_without_canvas_are_saved_and_rendered_as_before()
    {
        var tenantId = Guid.NewGuid();
        var site = await SeedWebsiteAsync(tenantId);

        var result = await SaveSectionsAsync(
            tenantId,
            site.HomePageId,
            [new SectionInput(SectionTypes.Hero, "Portada", """{"headline":"Hola"}""", null)]);

        Assert.True(result.IsSuccess, result.Error?.Description);
        Assert.Equal(0, await UsageCounterAsync(tenantId, site.Id));
        Assert.Equal(0, (await UsageAsync(tenantId, site.Id)).Value!.Current);
    }

    // ---------------------------------------------------------------- helpers

    private sealed record SeededSite(Guid Id, Guid HomePageId, Guid SecondPageId);

    private static string Canvas(params JsonObject[] objects) =>
        new JsonObject
        {
            ["width"] = 1200,
            ["height"] = 600,
            ["objects"] = new JsonArray(objects.Select(o => (JsonNode)o.DeepClone()).ToArray())
        }.ToJsonString();

    private static JsonObject Rect(Guid id, double x = 0, double y = 0) => new()
    {
        ["id"] = id.ToString(),
        ["type"] = "rectangle",
        ["x"] = x,
        ["y"] = y,
        ["width"] = 20,
        ["height"] = 20
    };

    private static JsonObject[] Rects(int count) =>
        Enumerable.Range(0, count).Select(i => Rect(Guid.NewGuid(), x: i % 50 * 20, y: i / 50 * 20)).ToArray();

    private static JsonObject Obj(string type, string? text, double x, double y, Action<JsonObject>? extra = null)
    {
        var obj = new JsonObject
        {
            ["id"] = Guid.NewGuid().ToString(),
            ["type"] = type,
            ["x"] = x,
            ["y"] = y,
            ["width"] = 300,
            ["height"] = 48
        };
        if (text is not null)
        {
            obj["text"] = text;
        }

        extra?.Invoke(obj);
        return obj;
    }

    private static SavePageSectionsCommand Command(Guid pageId, string canvasProps) =>
        new(pageId, [new SectionInput(SectionTypes.Canvas, "Lienzo", canvasProps, null)]);

    private Task<Result<PageDto>> SaveAsync(
        Guid tenantId, Guid pageId, string canvasProps) =>
        SaveSectionsAsync(tenantId, pageId, Command(pageId, canvasProps).Sections);

    private async Task<Result<PageDto>> SaveSectionsAsync(
        Guid tenantId, Guid pageId, IReadOnlyList<SectionInput> sections)
    {
        var tenant = new TestTenant(tenantId);
        await using var context = SitesDb(tenant);
        await using var billing = BillingDb(tenant);
        return await new SavePageSectionsHandler(tenant, new SitesRepository(context), Limits(billing, tenant))
            .Handle(new SavePageSectionsCommand(pageId, sections), default);
    }

    private async Task<Result<CanvasObjectUsageDto>> UsageAsync(Guid tenantId, Guid websiteId)
    {
        var tenant = new TestTenant(tenantId);
        await using var context = SitesDb(tenant);
        await using var billing = BillingDb(tenant);
        return await new GetCanvasObjectUsageHandler(tenant, new SitesRepository(context), Limits(billing, tenant))
            .Handle(new GetCanvasObjectUsageQuery(websiteId), default);
    }

    private async Task<SeededSite> SeedWebsiteAsync(Guid tenantId, string? canvasProps = null)
    {
        await using var context = SitesDb(new TestTenant(tenantId));
        var slug = "canvas-" + Guid.NewGuid().ToString("N")[..10];
        var website = Website.Create(tenantId, slug, slug).Value!;
        var home = website.AddPage("Inicio", string.Empty, isHome: true).Value!;
        var second = website.AddPage("Servicios", "servicios").Value!;
        if (canvasProps is not null)
        {
            Assert.True(CanvasContent.TryNormalize(canvasProps, out var normalized, out _, out var error), error);
            home.AddSection(SectionTypes.Canvas, "Lienzo", normalized);
        }

        context.Websites.Add(website);
        await context.SaveChangesAsync();
        return new SeededSite(website.Id, home.Id, second.Id);
    }

    private async Task<CanvasDocument> StoredCanvasAsync(Guid tenantId, Guid pageId)
    {
        await using var context = SitesDb(new TestTenant(tenantId));
        var section = await context.Set<Section>().AsNoTracking().SingleAsync(s => s.PageId == pageId && s.Type == SectionTypes.Canvas);
        using var props = JsonDocument.Parse(section.PropsJson);
        return CanvasContent.Read(props.RootElement.Clone());
    }

    private async Task<int> StoredObjectsAsync(Guid tenantId, Guid websiteId)
    {
        await using var context = SitesDb(new TestTenant(tenantId));
        var website = await new SitesRepository(context).GetWebsiteWithPagesAsync(websiteId);
        return website is null ? 0 : CanvasContent.CountObjects(website);
    }

    private async Task PreloadUsageAsync(Guid tenantId, Guid websiteId, int amount)
    {
        var tenant = new TestTenant(tenantId);
        await using var billing = BillingDb(tenant);
        // Registered as on the bigger plan: write the counter directly (Free would refuse more than 400).
        await new PlanLimitService(billing, tenant, TimeProvider.System).RegisterScopedUsageAsync(
            PlanLimit.ObjectsPerWebsite, websiteId.ToString(), Math.Min(amount, FreeLimit));
        if (amount > FreeLimit)
        {
            var usage = await billing.Usages.SingleAsync(u => u.LimitCode == nameof(PlanLimit.ObjectsPerWebsite));
            usage.Adjust(amount - FreeLimit);
            await billing.SaveChangesAsync();
        }
    }

    private async Task<int> UsageCounterAsync(Guid tenantId, Guid websiteId)
    {
        var tenant = new TestTenant(tenantId);
        await using var billing = BillingDb(tenant);
        return (await Limits(billing, tenant).CheckScopedAsync(PlanLimit.ObjectsPerWebsite, websiteId.ToString(), 0)).Current;
    }

    private static PlanLimitService Limits(BillingDbContext billing, TestTenant tenant) => new(billing, tenant, TimeProvider.System);

    private SitesTestDbContext SitesDb(ICurrentTenant tenant) =>
        new(new DbContextOptionsBuilder<SitesTestDbContext>().UseInMemoryDatabase(_sitesDb).Options, tenant);

    private BillingDbContext BillingDb(TestTenant tenant)
    {
        var context = new BillingDbContext(
            new DbContextOptionsBuilder<BillingDbContext>().UseInMemoryDatabase(_billingDb).Options,
            tenant,
            EmptyDomainEventDispatcher.Instance);
        context.Database.EnsureCreated();
        return context;
    }

    private sealed class TestTenant(Guid tenantId) : ICurrentTenant, ITenantContext
    {
        Guid? ICurrentTenant.TenantId => tenantId;

        Guid ITenantContext.TenantId => tenantId;

        public bool IsResolved => true;
    }

    private sealed class ReservationLostPlanLimits : IPlanLimitService
    {
        public Task<PlanCheckResult> CheckAsync(PlanLimit limit, int requested = 1, CancellationToken ct = default) =>
            Task.FromResult(new PlanCheckResult(true, limit, 398, FreeLimit, null, "Free"));

        public Task RegisterUsageAsync(PlanLimit limit, int amount, CancellationToken ct = default) =>
            amount > 0
                ? throw new PlanLimitExceededException(new PlanCheckResult(false, limit, FreeLimit, FreeLimit, "limit", "Free"))
                : Task.CompletedTask;
    }

    private sealed class RecordingPlanLimits : IPlanLimitService
    {
        public List<(PlanLimit Limit, string Scope, int Amount)> Registered { get; } = [];

        public Task<PlanCheckResult> CheckAsync(PlanLimit limit, int requested = 1, CancellationToken ct = default) =>
            Task.FromResult(new PlanCheckResult(true, limit, 0, int.MaxValue, null));

        public Task RegisterUsageAsync(PlanLimit limit, int amount, CancellationToken ct = default) => Task.CompletedTask;

        public Task RegisterScopedUsageAsync(PlanLimit limit, string scopeKey, int amount, CancellationToken ct = default)
        {
            Registered.Add((limit, scopeKey, amount));
            return Task.CompletedTask;
        }
    }

    private sealed class NullAuditLogger : IAuditLogger
    {
        public Task LogAsync(AuditEntry entry, CancellationToken ct) => Task.CompletedTask;
    }
}
