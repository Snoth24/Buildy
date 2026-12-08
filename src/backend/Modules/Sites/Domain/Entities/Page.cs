using Buildy.BuildingBlocks.SharedKernel.Domain;
using Buildy.Modules.Sites.Domain.ValueObjects;

namespace Buildy.Modules.Sites.Domain.Entities;

public sealed class Page : Entity<Guid>, ITenantOwned
{
    private readonly List<Section> _sections = [];

    private Page()
    {
    }

    internal Page(
        Guid id,
        Guid tenantId,
        Guid websiteId,
        string title,
        string slug,
        string? description,
        int order,
        bool isHome,
        DateTimeOffset now)
        : base(id)
    {
        TenantId = tenantId;
        WebsiteId = websiteId;
        Title = title;
        Slug = slug;
        Description = description;
        Order = order;
        IsHome = isHome;
        SeoTitle = title;
        SeoDescription = description ?? string.Empty;
        CreatedAtUtc = now;
        UpdatedAtUtc = now;
    }

    public Guid TenantId { get; private set; }
    public Guid WebsiteId { get; private set; }
    public string Title { get; private set; } = string.Empty;
    public string Slug { get; private set; } = string.Empty;
    public string? Description { get; private set; }
    public int Order { get; private set; }
    public bool IsHome { get; private set; }
    public bool IsPublished { get; private set; }
    public string SeoTitle { get; private set; } = string.Empty;
    public string SeoDescription { get; private set; } = string.Empty;
    public string SeoKeywords { get; private set; } = string.Empty;
    public bool NoIndex { get; private set; }

    /// <summary>Image for social previews (Open Graph); https or a site-relative path.</summary>
    public string? OgImageUrl { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; private set; }
    public DateTimeOffset UpdatedAtUtc { get; private set; }
    public DateTimeOffset? PublishedAtUtc { get; private set; }

    public IReadOnlyCollection<Section> Sections => _sections.AsReadOnly();

    public static Page Create(
        Guid tenantId,
        Guid websiteId,
        string title,
        string? slug,
        int order,
        bool isHome = false,
        string? description = null,
        DateTimeOffset? now = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        var cleanSlug = isHome ? string.Empty : SlugHelper.Normalize(slug ?? title, allowEmpty: false);
        var ts = now ?? DateTimeOffset.UtcNow;
        return new Page(
            Guid.NewGuid(),
            tenantId,
            websiteId,
            title.Trim(),
            cleanSlug,
            description?.Trim(),
            order,
            isHome,
            ts);
    }

    public Section AddSection(
        string type,
        string? name = null,
        string? propsJson = null,
        string? stylesJson = null,
        bool isVisible = true,
        DateTimeOffset? now = null)
    {
        var section = Section.Create(
            TenantId,
            Id,
            type,
            _sections.Count,
            name,
            propsJson,
            stylesJson,
            isVisible,
            now);
        _sections.Add(section);
        UpdatedAtUtc = now ?? DateTimeOffset.UtcNow;
        return section;
    }

    /// <summary>
    /// Makes the page contain exactly <paramref name="drafts"/>, in that order. Sections whose id
    /// matches an existing section of this page (and keeps the same type) are updated in place and
    /// keep their id; the rest are created with a new server-side id; missing ones are removed.
    /// Ids that belong to other pages are never reused.
    /// </summary>
    public void SyncSections(IReadOnlyList<SectionDraft> drafts, DateTimeOffset now)
    {
        var existing = _sections.ToDictionary(s => s.Id);
        var reused = new HashSet<Guid>();
        var next = new List<Section>(drafts.Count);

        for (var order = 0; order < drafts.Count; order++)
        {
            var draft = drafts[order];
            var type = draft.Type.Trim().ToLowerInvariant();
            if (draft.Id is Guid id &&
                existing.TryGetValue(id, out var current) &&
                current.Type == type &&
                reused.Add(id))
            {
                current.Update(draft.Name, draft.PropsJson, draft.StylesJson, draft.IsVisible, order, now);
                next.Add(current);
            }
            else
            {
                next.Add(Section.Create(TenantId, Id, type, order, draft.Name, draft.PropsJson, draft.StylesJson, draft.IsVisible, now));
            }
        }

        _sections.Clear();
        _sections.AddRange(next);
        UpdatedAtUtc = now;
    }

    public void UpdateSeo(string? seoTitle, string? seoDescription, string? seoKeywords, bool noIndex, DateTimeOffset now)
    {
        SeoTitle = (seoTitle ?? Title).Trim();
        SeoDescription = (seoDescription ?? string.Empty).Trim();
        SeoKeywords = (seoKeywords ?? string.Empty).Trim();
        NoIndex = noIndex;
        UpdatedAtUtc = now;
    }

    public void SetOgImage(string? ogImageUrl, DateTimeOffset now)
    {
        OgImageUrl = string.IsNullOrWhiteSpace(ogImageUrl) ? null : ogImageUrl.Trim();
        UpdatedAtUtc = now;
    }

    public void UpdateMetadata(string title, string? slug, string? description, int order, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        Title = title.Trim();
        if (!IsHome && slug is not null)
        {
            Slug = SlugHelper.Normalize(slug, allowEmpty: false);
        }
        Description = description?.Trim();
        Order = order;
        UpdatedAtUtc = now;
    }

    internal void MarkPublished(DateTimeOffset now)
    {
        IsPublished = true;
        PublishedAtUtc = now;
        UpdatedAtUtc = now;
    }

    internal void MarkUnpublished(DateTimeOffset now)
    {
        IsPublished = false;
        UpdatedAtUtc = now;
    }

    internal Page CloneFor(Guid targetWebsiteId, DateTimeOffset now)
    {
        var copy = new Page(
            Guid.NewGuid(),
            TenantId,
            targetWebsiteId,
            Title,
            Slug,
            Description,
            Order,
            IsHome,
            now);
        copy.UpdateSeo(SeoTitle, SeoDescription, SeoKeywords, NoIndex, now);
        copy.OgImageUrl = OgImageUrl;

        foreach (var section in _sections.OrderBy(s => s.Order))
        {
            copy._sections.Add(section.CloneFor(copy.Id, now));
        }

        return copy;
    }
}

/// <summary>Desired state of a section when saving a page from the builder.</summary>
public sealed record SectionDraft(
    Guid? Id,
    string Type,
    string? Name,
    string PropsJson,
    string StylesJson,
    bool IsVisible);
