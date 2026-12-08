using Buildy.BuildingBlocks.SharedKernel.Domain;

namespace Buildy.Modules.Sites.Domain.Entities;

public sealed class MediaFile : AggregateRoot<Guid>, ITenantOwned
{
    private MediaFile()
    {
    }

    private MediaFile(
        Guid id,
        Guid tenantId,
        Guid? websiteId,
        string fileName,
        string originalName,
        string mimeType,
        long sizeBytes,
        string blobPath,
        string url,
        string? altText,
        Guid uploadedBy,
        DateTimeOffset now)
        : base(id)
    {
        TenantId = tenantId;
        WebsiteId = websiteId;
        FileName = fileName;
        OriginalName = originalName;
        MimeType = mimeType;
        SizeBytes = sizeBytes;
        BlobPath = blobPath;
        Url = url;
        AltText = altText;
        UploadedBy = uploadedBy;
        CreatedAtUtc = now;
    }

    public Guid TenantId { get; private set; }
    public Guid? WebsiteId { get; private set; }
    public string FileName { get; private set; } = string.Empty;
    public string OriginalName { get; private set; } = string.Empty;
    public string MimeType { get; private set; } = string.Empty;
    public long SizeBytes { get; private set; }
    public string BlobPath { get; private set; } = string.Empty;
    public string Url { get; private set; } = string.Empty;
    public string? AltText { get; private set; }
    public Guid UploadedBy { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; private set; }

    public static MediaFile Create(
        Guid tenantId,
        Guid? websiteId,
        string fileName,
        string originalName,
        string mimeType,
        long sizeBytes,
        string blobPath,
        string url,
        Guid uploadedBy,
        string? altText = null,
        DateTimeOffset? now = null,
        Guid? id = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
        ArgumentException.ThrowIfNullOrWhiteSpace(blobPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(url);

        return new MediaFile(
            id ?? Guid.NewGuid(),
            tenantId,
            websiteId,
            fileName.Trim(),
            originalName.Trim(),
            mimeType.Trim().ToLowerInvariant(),
            sizeBytes,
            blobPath.Trim(),
            url.Trim(),
            altText?.Trim(),
            uploadedBy,
            now ?? DateTimeOffset.UtcNow);
    }
}
