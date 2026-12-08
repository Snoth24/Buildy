using Buildy.BuildingBlocks.SharedKernel.Domain;
using Buildy.Modules.Sites.Domain.Errors;
using Buildy.Modules.Sites.Domain.Events;
using Buildy.Modules.Sites.Domain.ValueObjects;

namespace Buildy.Modules.Sites.Domain.Entities;

public sealed class Website : AggregateRoot<Guid>, ITenantOwned
{
    private readonly List<Page> _pages = [];

    private Website()
    {
    }

    private Website(
        Guid id,
        Guid tenantId,
        string name,
        string slug,
        string? description,
        Guid? templateId,
        string globalStylesJson,
        string seoJson,
        string settingsJson,
        DateTimeOffset now)
        : base(id)
    {
        TenantId = tenantId;
        Name = name;
        Slug = slug;
        Description = description;
        TemplateId = templateId;
        GlobalStylesJson = globalStylesJson;
        SeoJson = seoJson;
        SettingsJson = settingsJson;
        Status = WebsiteStatus.Draft;
        CreatedAtUtc = now;
        UpdatedAtUtc = now;
    }

    public Guid TenantId { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public string Slug { get; private set; } = string.Empty;
    public string? Description { get; private set; }
    public Guid? TemplateId { get; private set; }
    public WebsiteStatus Status { get; private set; }
    public string? PublishedUrl { get; private set; }
    public string? CustomDomain { get; private set; }
    public DomainStatus CustomDomainStatus { get; private set; } = DomainStatus.None;
    public string? CustomDomainVerificationToken { get; private set; }
    public SslStatus SslStatus { get; private set; } = SslStatus.None;
    public string GlobalStylesJson { get; private set; } = "{}";
    public string SeoJson { get; private set; } = "{}";
    public string SettingsJson { get; private set; } = "{}";
    public string WhatsAppJson { get; private set; } = "{}";
    public DateTimeOffset CreatedAtUtc { get; private set; }
    public DateTimeOffset UpdatedAtUtc { get; private set; }
    public DateTimeOffset? PublishedAtUtc { get; private set; }

    /// <summary>
    /// What the public site serves: a copy taken when publishing, so later edits in the builder
    /// are not visible until the site is published again.
    /// </summary>
    public string? PublishedSnapshotJson { get; private set; }

    public DateTimeOffset? CustomDomainVerifiedAtUtc { get; private set; }

    public IReadOnlyCollection<Page> Pages => _pages.AsReadOnly();

    public static Result<Website> Create(
        Guid tenantId,
        string name,
        string slug,
        string? description = null,
        Guid? templateId = null,
        string? globalStylesJson = null,
        string? seoJson = null,
        string? settingsJson = null,
        DateTimeOffset? now = null)
    {
        if (tenantId == Guid.Empty)
        {
            return Result<Website>.Failure(SiteErrors.TenantRequired);
        }

        if (string.IsNullOrWhiteSpace(name))
        {
            return Result<Website>.Failure(SiteErrors.Validation("Website name is required."));
        }

        var cleanSlug = SlugHelper.Normalize(slug);
        if (!SlugHelper.IsValidWebsiteSlug(cleanSlug))
        {
            return Result<Website>.Failure(SiteErrors.InvalidSlug);
        }

        var ts = now ?? DateTimeOffset.UtcNow;
        var site = new Website(
            Guid.NewGuid(),
            tenantId,
            name.Trim(),
            cleanSlug,
            description?.Trim(),
            templateId,
            string.IsNullOrWhiteSpace(globalStylesJson) ? "{}" : globalStylesJson,
            string.IsNullOrWhiteSpace(seoJson) ? "{}" : seoJson,
            string.IsNullOrWhiteSpace(settingsJson) ? "{}" : settingsJson,
            ts);

        site.AddDomainEvent(new SiteCreatedDomainEvent(site.Id, tenantId, cleanSlug));
        return Result<Website>.Success(site);
    }

    public Result<Page> AddPage(
        string title,
        string? slug,
        bool isHome = false,
        string? description = null,
        DateTimeOffset? now = null)
    {
        var ts = now ?? DateTimeOffset.UtcNow;
        var cleanSlug = isHome ? string.Empty : SlugHelper.Normalize(slug ?? title);

        if (_pages.Any(p => string.Equals(p.Slug, cleanSlug, StringComparison.OrdinalIgnoreCase)))
        {
            return Result<Page>.Failure(SiteErrors.PageSlugAlreadyInUse);
        }

        var page = Page.Create(TenantId, Id, title, cleanSlug, _pages.Count, isHome, description, ts);
        _pages.Add(page);
        UpdatedAtUtc = ts;
        return Result<Page>.Success(page);
    }

    public Result UpdateDetails(
        string? name,
        string? slug,
        string? description,
        string? seoJson = null,
        string? settingsJson = null,
        string? globalStylesJson = null,
        DateTimeOffset? now = null)
    {
        if (name is not null)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                return Result.Failure(SiteErrors.Validation("Website name cannot be empty."));
            }
            Name = name.Trim();
        }

        if (slug is not null)
        {
            var cleanSlug = SlugHelper.Normalize(slug);
            if (!SlugHelper.IsValidWebsiteSlug(cleanSlug))
            {
                return Result.Failure(SiteErrors.InvalidSlug);
            }
            if (PublishedUrl is not null && Uri.TryCreate(PublishedUrl, UriKind.Absolute, out var url) &&
                url.Host.StartsWith(Slug + ".", StringComparison.OrdinalIgnoreCase))
            {
                // Keep the public URL in step with the new free subdomain.
                PublishedUrl = $"https://{cleanSlug}.{url.Host[(Slug.Length + 1)..]}";
            }

            Slug = cleanSlug;
        }

        if (description is not null)
        {
            Description = description.Trim();
        }

        if (!string.IsNullOrWhiteSpace(seoJson))
        {
            SeoJson = seoJson;
        }

        if (!string.IsNullOrWhiteSpace(settingsJson))
        {
            SettingsJson = settingsJson;
        }

        if (!string.IsNullOrWhiteSpace(globalStylesJson))
        {
            GlobalStylesJson = globalStylesJson;
        }

        UpdatedAtUtc = now ?? DateTimeOffset.UtcNow;
        return Result.Success();
    }

    public Result<Website> Duplicate(string newName, string newSlug, DateTimeOffset? now = null)
    {
        var ts = now ?? DateTimeOffset.UtcNow;
        var cleanSlug = SlugHelper.Normalize(newSlug);
        if (!SlugHelper.IsValidWebsiteSlug(cleanSlug))
        {
            return Result<Website>.Failure(SiteErrors.InvalidSlug);
        }

        if (string.IsNullOrWhiteSpace(newName))
        {
            return Result<Website>.Failure(SiteErrors.Validation("Website name is required."));
        }

        var clone = new Website(
            Guid.NewGuid(),
            TenantId,
            newName.Trim(),
            cleanSlug,
            Description,
            TemplateId,
            GlobalStylesJson,
            SeoJson,
            SettingsJson,
            ts)
        {
            WhatsAppJson = WhatsAppJson
        };

        foreach (var page in _pages.OrderBy(p => p.Order))
        {
            clone._pages.Add(page.CloneFor(clone.Id, ts));
        }

        clone.AddDomainEvent(new SiteDuplicatedDomainEvent(clone.Id, Id, TenantId));
        return Result<Website>.Success(clone);
    }

    /// <summary>Publishes (or republishes) the site with the given snapshot of its content.</summary>
    public Result Publish(string baseDomain, string snapshotJson, DateTimeOffset? now = null)
    {
        if (_pages.Count == 0)
        {
            return Result.Failure(SiteErrors.CannotPublishWithoutPages);
        }

        if (string.IsNullOrWhiteSpace(snapshotJson))
        {
            return Result.Failure(SiteErrors.Validation("A published snapshot is required."));
        }

        var cleanBase = string.IsNullOrWhiteSpace(baseDomain) ? "buildy.local" : baseDomain.Trim().Trim('.');
        var ts = now ?? DateTimeOffset.UtcNow;

        Status = WebsiteStatus.Published;
        PublishedUrl = $"https://{Slug}.{cleanBase}";
        PublishedSnapshotJson = snapshotJson;
        PublishedAtUtc = ts;
        UpdatedAtUtc = ts;

        foreach (var page in _pages)
        {
            page.MarkPublished(ts);
        }

        AddDomainEvent(new SitePublishedDomainEvent(Id, TenantId, PublishedUrl));
        return Result.Success();
    }

    public void Unpublish(DateTimeOffset? now = null)
    {
        var ts = now ?? DateTimeOffset.UtcNow;
        Status = WebsiteStatus.Unpublished;
        UpdatedAtUtc = ts;

        foreach (var page in _pages)
        {
            page.MarkUnpublished(ts);
        }

        AddDomainEvent(new SiteUnpublishedDomainEvent(Id, TenantId));
    }

    /// <summary>Starts connecting a custom domain; it is served only after <see cref="MarkCustomDomainVerified"/>.</summary>
    public Result ConnectCustomDomain(string domain, string verificationToken, DateTimeOffset now)
    {
        if (CustomDomain is not null)
        {
            return Result.Failure(SiteErrors.WebsiteAlreadyHasCustomDomain);
        }

        CustomDomain = domain;
        CustomDomainVerificationToken = verificationToken;
        CustomDomainStatus = DomainStatus.Pending;
        SslStatus = SslStatus.None;
        CustomDomainVerifiedAtUtc = null;
        UpdatedAtUtc = now;
        return Result.Success();
    }

    /// <summary>Ownership proven through DNS; HTTPS is then provisioned by the edge (Front Door).</summary>
    public Result MarkCustomDomainVerified(DateTimeOffset now)
    {
        if (CustomDomain is null)
        {
            return Result.Failure(SiteErrors.CustomDomainNotConnected);
        }

        if (CustomDomainStatus != DomainStatus.Verified)
        {
            CustomDomainStatus = DomainStatus.Verified;
            SslStatus = SslStatus.Pending;
            CustomDomainVerifiedAtUtc = now;
            UpdatedAtUtc = now;
        }

        return Result.Success();
    }

    public Result MarkCustomDomainVerificationFailed(DateTimeOffset now)
    {
        if (CustomDomain is null)
        {
            return Result.Failure(SiteErrors.CustomDomainNotConnected);
        }

        // A verified domain stays verified: a transient DNS failure must not take the site down.
        if (CustomDomainStatus != DomainStatus.Verified)
        {
            CustomDomainStatus = DomainStatus.Failed;
            UpdatedAtUtc = now;
        }

        return Result.Success();
    }

    public Result DisconnectCustomDomain(DateTimeOffset now)
    {
        if (CustomDomain is null)
        {
            return Result.Failure(SiteErrors.CustomDomainNotConnected);
        }

        CustomDomain = null;
        CustomDomainVerificationToken = null;
        CustomDomainStatus = DomainStatus.None;
        SslStatus = SslStatus.None;
        CustomDomainVerifiedAtUtc = null;
        UpdatedAtUtc = now;
        return Result.Success();
    }

    public void UpdateWhatsApp(string whatsAppJson, DateTimeOffset? now = null)
    {
        WhatsAppJson = string.IsNullOrWhiteSpace(whatsAppJson) ? "{}" : whatsAppJson;
        UpdatedAtUtc = now ?? DateTimeOffset.UtcNow;
    }

    public void UpdatePublishedSnapshot(string snapshotJson, DateTimeOffset? now = null)
    {
        if (Status != WebsiteStatus.Published || string.IsNullOrWhiteSpace(snapshotJson))
        {
            throw new InvalidOperationException("Only a published website can refresh its published snapshot.");
        }

        PublishedSnapshotJson = snapshotJson;
        UpdatedAtUtc = now ?? DateTimeOffset.UtcNow;
    }
}
