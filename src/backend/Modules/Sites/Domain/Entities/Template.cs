using Buildy.BuildingBlocks.SharedKernel.Domain;

namespace Buildy.Modules.Sites.Domain.Entities;

/// <summary>
/// Global business template catalog entity (pages, sections, and styles stored as structured JSON).
/// </summary>
public sealed class Template : AggregateRoot<Guid>
{
    private Template()
    {
    }

    private Template(
        Guid id,
        string name,
        string displayName,
        string description,
        string category,
        string tagsJson,
        string previewImageUrl,
        string thumbnailUrl,
        string globalStylesJson,
        string seoDefaultsJson,
        string pagesJson,
        bool isSystem,
        bool isActive,
        string version,
        DateTimeOffset now)
        : base(id)
    {
        Name = name;
        DisplayName = displayName;
        Description = description;
        Category = category;
        TagsJson = tagsJson;
        PreviewImageUrl = previewImageUrl;
        ThumbnailUrl = thumbnailUrl;
        GlobalStylesJson = globalStylesJson;
        SeoDefaultsJson = seoDefaultsJson;
        PagesJson = pagesJson;
        IsSystem = isSystem;
        IsActive = isActive;
        Version = version;
        CreatedAtUtc = now;
        UpdatedAtUtc = now;
    }

    public string Name { get; private set; } = string.Empty;
    public string DisplayName { get; private set; } = string.Empty;
    public string Description { get; private set; } = string.Empty;
    public string Category { get; private set; } = "business";
    public string TagsJson { get; private set; } = "[]";
    public string PreviewImageUrl { get; private set; } = string.Empty;
    public string ThumbnailUrl { get; private set; } = string.Empty;
    public string GlobalStylesJson { get; private set; } = "{}";
    public string SeoDefaultsJson { get; private set; } = "{}";
    public string PagesJson { get; private set; } = "[]";
    public bool IsSystem { get; private set; } = true;
    public bool IsActive { get; private set; } = true;
    public string Version { get; private set; } = "1.0.0";
    public DateTimeOffset CreatedAtUtc { get; private set; }
    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public static Template Create(
        Guid id,
        string name,
        string displayName,
        string description,
        string category,
        string tagsJson,
        string previewImageUrl,
        string thumbnailUrl,
        string globalStylesJson,
        string seoDefaultsJson,
        string pagesJson,
        bool isSystem = true,
        bool isActive = true,
        string version = "1.0.0",
        DateTimeOffset? now = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(displayName);
        return new Template(
            id,
            name.Trim(),
            displayName.Trim(),
            description.Trim(),
            category.Trim().ToLowerInvariant(),
            tagsJson,
            previewImageUrl,
            thumbnailUrl,
            globalStylesJson,
            seoDefaultsJson,
            pagesJson,
            isSystem,
            isActive,
            version,
            now ?? DateTimeOffset.UtcNow);
    }
}
