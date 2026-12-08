using System.Text.Json;

namespace Buildy.Modules.Sites.Application.Contracts;

public sealed record PaginatedResult<T>(
    IReadOnlyList<T> Items,
    int Page,
    int PageSize,
    int TotalItems,
    int TotalPages);

public sealed record PageSummaryDto(
    Guid Id,
    string Title,
    string Slug,
    int Order,
    bool IsHome,
    bool IsPublished,
    int SectionsCount,
    DateTimeOffset UpdatedAtUtc);

public sealed record WebsiteDto(
    Guid Id,
    Guid TenantId,
    string Name,
    string Slug,
    string? Description,
    Guid? TemplateId,
    string Status,
    string? PublishedUrl,
    string? CustomDomain,
    string CustomDomainStatus,
    string SslStatus,
    string GlobalStylesJson,
    string SeoJson,
    string SettingsJson,
    string WhatsAppJson,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc,
    DateTimeOffset? PublishedAtUtc,
    IReadOnlyList<PageSummaryDto> Pages);

public sealed record WebsiteListItemDto(
    Guid Id,
    Guid TenantId,
    string Name,
    string Slug,
    string? Description,
    Guid? TemplateId,
    string Status,
    string? PublishedUrl,
    string? CustomDomain,
    string CustomDomainStatus,
    string SslStatus,
    int PagesCount,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc,
    DateTimeOffset? PublishedAtUtc);

public sealed record SectionDto(
    Guid Id,
    Guid PageId,
    string Type,
    int Order,
    string? Name,
    JsonElement Props,
    JsonElement Styles,
    bool IsVisible,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc);

public sealed record PageDto(
    Guid Id,
    Guid WebsiteId,
    string Title,
    string Slug,
    string? Description,
    int Order,
    bool IsHome,
    bool IsPublished,
    string SeoTitle,
    string SeoDescription,
    string SeoKeywords,
    bool NoIndex,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc,
    DateTimeOffset? PublishedAtUtc,
    IReadOnlyList<SectionDto> Sections,
    string? OgImageUrl = null);

public sealed record TemplateDto(
    Guid Id,
    string Name,
    string DisplayName,
    string Description,
    string Category,
    string TagsJson,
    string PreviewImageUrl,
    string ThumbnailUrl,
    string GlobalStylesJson,
    string SeoDefaultsJson,
    string PagesJson,
    bool IsSystem,
    string Version);

public sealed record SitesDashboardStatsDto(
    int TotalWebsites,
    int PublishedWebsites,
    int DraftWebsites,
    int TotalLeads,
    int TotalMediaFiles,
    long TotalMediaBytes);

/// <summary>Image metadata returned by the media library API.</summary>
public sealed record MediaFileDto(
    Guid Id,
    Guid TenantId,
    Guid? WebsiteId,
    string FileName,
    string OriginalName,
    string MimeType,
    long Size,
    string Url,
    IReadOnlyList<string> Tags,
    string? Alt,
    bool IsPublic,
    Guid UploadedBy,
    DateTimeOffset CreatedAt);

/// <summary>A captured lead returned by the Sites API.</summary>
public sealed record LeadDto(
    Guid Id,
    Guid WebsiteId,
    Guid? PageId,
    Guid? FormId,
    JsonElement Data,
    string Source,
    string Status,
    string? Notes,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

/// <summary>A form section and its published input definitions.</summary>
public sealed record FormDto(
    Guid Id,
    Guid WebsiteId,
    Guid PageId,
    Guid SectionId,
    string ComponentId,
    string Name,
    IReadOnlyList<FormFieldDto> Fields,
    FormSettingsDto Settings,
    int SubmissionsCount,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

/// <summary>One input displayed in a website form.</summary>
public sealed record FormFieldDto(
    string Id,
    string Type,
    string Label,
    bool IsRequired,
    int Order);

/// <summary>Submission behavior configured for a website form.</summary>
public sealed record FormSettingsDto(
    string SubmitButtonText,
    string SuccessMessage,
    string ErrorMessage);

/// <summary>Form data submitted from a published website.</summary>
public sealed record CreateLeadRequest
{
    public required Guid WebsiteId { get; init; }
    public Guid? PageId { get; init; }
    public Guid? FormId { get; init; }
    public required Dictionary<string, JsonElement> Data { get; init; }
    public string? Source { get; init; }
}

/// <summary>WhatsApp configuration shown on a website.</summary>
public sealed record WhatsAppConfigDto(
    Guid Id,
    Guid WebsiteId,
    string PhoneNumber,
    string? DefaultMessage,
    string ButtonText,
    string Position,
    bool ShowOnMobile,
    bool ShowOnDesktop,
    bool PrefillMessage,
    bool TrackClicks,
    bool IsActive,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

/// <summary>Updates the WhatsApp contact button for a website.</summary>
public sealed record UpdateWhatsAppConfigRequest
{
    public required string PhoneNumber { get; init; }
    public string? DefaultMessage { get; init; }
    public string? ButtonText { get; init; }
    public string? Position { get; init; }
    public bool? ShowOnMobile { get; init; }
    public bool? ShowOnDesktop { get; init; }
    public bool? PrefillMessage { get; init; }
    public bool? TrackClicks { get; init; }
    public bool? IsActive { get; init; }
}
