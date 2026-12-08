using Buildy.Modules.Sites.Domain.Entities;
using Buildy.Modules.Sites.Domain.Errors;
using Buildy.Modules.Sites.Domain.Events;
using Buildy.Modules.Sites.Domain.ValueObjects;
using Xunit;

namespace Buildy.Modules.Sites.Persistence.Tests;

public sealed class SitesDomainTests
{
    [Fact]
    public void Publishing_requires_pages_and_snapshot_and_unpublishing_changes_state()
    {
        var tenantId = Guid.NewGuid();
        var now = new DateTimeOffset(2026, 12, 6, 12, 0, 0, TimeSpan.Zero);
        var created = Website.Create(tenantId, "Vet Huellitas", "vet-huellitas", now: now);

        Assert.True(created.IsSuccess);
        var website = created.Value!;
        Assert.Contains(website.DomainEvents, domainEvent => domainEvent is SiteCreatedDomainEvent);
        Assert.Equal(SiteErrors.CannotPublishWithoutPages, website.Publish("buildy.test", "{}").Error);

        Assert.True(website.AddPage("Inicio", string.Empty, isHome: true, now: now).IsSuccess);
        Assert.Equal("Sites.Validation", website.Publish("buildy.test", " ").Error!.Code);

        var published = website.Publish("buildy.test", """{"published":true}""", now);

        Assert.True(published.IsSuccess);
        Assert.Equal(WebsiteStatus.Published, website.Status);
        Assert.Equal("https://vet-huellitas.buildy.test", website.PublishedUrl);
        Assert.Equal("""{"published":true}""", website.PublishedSnapshotJson);
        Assert.Contains(website.DomainEvents, domainEvent => domainEvent is SitePublishedDomainEvent);

        website.Unpublish(now.AddMinutes(1));

        Assert.Equal(WebsiteStatus.Unpublished, website.Status);
        Assert.Contains(website.DomainEvents, domainEvent => domainEvent is SiteUnpublishedDomainEvent);
    }

    [Fact]
    public void Duplicating_a_published_website_copies_pages_as_a_new_draft()
    {
        var tenantId = Guid.NewGuid();
        var website = Website.Create(tenantId, "Vet Huellitas", "vet-huellitas").Value!;
        var originalPage = website.AddPage("Inicio", string.Empty, isHome: true).Value!;
        Assert.True(website.Publish("buildy.test", """{"published":true}""").IsSuccess);

        var duplicate = website.Duplicate("Vet Huellitas 2", "vet-huellitas-2");

        Assert.True(duplicate.IsSuccess);
        Assert.Equal(tenantId, duplicate.Value!.TenantId);
        Assert.Equal(WebsiteStatus.Draft, duplicate.Value.Status);
        Assert.Null(duplicate.Value.PublishedUrl);
        Assert.Null(duplicate.Value.PublishedSnapshotJson);
        var duplicatedPage = Assert.Single(duplicate.Value.Pages);
        Assert.NotEqual(originalPage.Id, duplicatedPage.Id);
        Assert.Equal(originalPage.Title, duplicatedPage.Title);
        Assert.Contains(
            duplicate.Value.DomainEvents,
            domainEvent => domainEvent is SiteDuplicatedDomainEvent);
    }
}
