using Buildy.BuildingBlocks.Application.Contracts;
using Buildy.BuildingBlocks.Application.CQRS;
using Buildy.BuildingBlocks.Domain.MultiTenancy;
using Buildy.BuildingBlocks.Domain.Security;
using Buildy.BuildingBlocks.SharedKernel.Domain;
using Buildy.Modules.Sites.Application.Abstractions;
using Buildy.Modules.Sites.Application.Content;
using Buildy.Modules.Sites.Application.Contracts;
using Buildy.Modules.Sites.Application.Options;
using Buildy.Modules.Sites.Domain.Entities;
using Buildy.Modules.Sites.Domain.Errors;

namespace Buildy.Modules.Sites.Application.UseCases.Engagement;

public sealed record GetMediaFilesQuery(Guid? WebsiteId, int Page, int PageSize)
    : IQuery<Result<PaginatedResult<MediaFileDto>>>;

public sealed record UploadMediaFileCommand(
    Guid? WebsiteId,
    string OriginalName,
    string MimeType,
    string? AltText,
    string PublicOrigin,
    byte[] Content) : ICommand<Result<MediaFileDto>>;

public sealed record DeleteMediaFileCommand(Guid MediaFileId) : ICommand<Result>;

public static class MediaFilePolicy
{
    public static bool IsValid(byte[] content, string mimeType, SitesOptions options)
    {
        if (content.Length == 0 ||
            content.LongLength > options.MaxMediaFileSizeBytes ||
            !options.AllowedMediaMimeTypes.Contains(mimeType, StringComparer.OrdinalIgnoreCase))
        {
            return false;
        }

        // The signature decides the type, never the client (shared with MediaUploadValidator, Tarea 15B).
        var detectedType = MediaUploadValidator.DetectContentType(content);
        return string.Equals(detectedType, mimeType, StringComparison.OrdinalIgnoreCase);
    }

    public static string GetExtension(string mimeType) =>
        mimeType.ToLowerInvariant() switch
        {
            "image/jpeg" => ".jpg",
            "image/png" => ".png",
            "image/webp" => ".webp",
            "image/gif" => ".gif",
            _ => throw new ArgumentOutOfRangeException(nameof(mimeType))
        };
}

public sealed class GetMediaFilesHandler(
    ICurrentTenant currentTenant,
    ISitesRepository repository) : IQueryHandler<GetMediaFilesQuery, Result<PaginatedResult<MediaFileDto>>>
{
    public async Task<Result<PaginatedResult<MediaFileDto>>> Handle(
        GetMediaFilesQuery query,
        CancellationToken cancellationToken)
    {
        if (currentTenant.TenantId is not Guid tenantId || tenantId == Guid.Empty)
        {
            return Result<PaginatedResult<MediaFileDto>>.Failure(SiteErrors.TenantRequired);
        }

        if (query.WebsiteId is Guid websiteId && await repository.GetWebsiteAsync(websiteId, cancellationToken) is null)
        {
            return Result<PaginatedResult<MediaFileDto>>.Failure(SiteErrors.WebsiteNotFound);
        }

        var page = Math.Max(1, query.Page);
        var pageSize = Math.Clamp(query.PageSize, 1, 100);
        var files = await repository.ListMediaFilesAsync(query.WebsiteId, page, pageSize, cancellationToken);
        var total = await repository.CountMediaFilesAsync(query.WebsiteId, cancellationToken);
        var totalPages = (int)Math.Ceiling(total / (double)pageSize);
        return Result<PaginatedResult<MediaFileDto>>.Success(new PaginatedResult<MediaFileDto>(
            files.Select(ToDto).ToArray(),
            page,
            pageSize,
            total,
            totalPages));
    }

    internal static MediaFileDto ToDto(MediaFile mediaFile) =>
        new(
            mediaFile.Id,
            mediaFile.TenantId,
            mediaFile.WebsiteId,
            mediaFile.FileName,
            mediaFile.OriginalName,
            mediaFile.MimeType,
            mediaFile.SizeBytes,
            mediaFile.Url,
            [],
            mediaFile.AltText,
            mediaFile.WebsiteId is not null,
            mediaFile.UploadedBy,
            mediaFile.CreatedAtUtc);
}

public sealed class UploadMediaFileHandler(
    ICurrentTenant currentTenant,
    ICurrentUser currentUser,
    ISitesRepository repository,
    ISitesBlobStorage blobStorage,
    IPlanLimitService planLimitService,
    IAuditLogger auditLogger,
    SitesOptions options) : ICommandHandler<UploadMediaFileCommand, Result<MediaFileDto>>
{
    private const long BytesPerMegabyte = 1024 * 1024;

    public async Task<Result<MediaFileDto>> Handle(
        UploadMediaFileCommand command,
        CancellationToken cancellationToken)
    {
        if (currentTenant.TenantId is not Guid tenantId || tenantId == Guid.Empty)
        {
            return Result<MediaFileDto>.Failure(SiteErrors.TenantRequired);
        }

        if (command.WebsiteId is Guid websiteId &&
            await repository.GetWebsiteAsync(websiteId, cancellationToken) is null)
        {
            return Result<MediaFileDto>.Failure(SiteErrors.WebsiteNotFound);
        }

        if (!MediaFilePolicy.IsValid(command.Content, command.MimeType, options))
        {
            return Result<MediaFileDto>.Failure(SiteErrors.InvalidMediaFile);
        }

        var sizeMb = checked((int)Math.Max(1, (command.Content.LongLength + BytesPerMegabyte - 1) / BytesPerMegabyte));
        var storageLimit = await planLimitService.CheckAsync(PlanLimit.StorageMb, sizeMb, cancellationToken);
        if (!storageLimit.Allowed)
        {
            return Result<MediaFileDto>.Failure(
                SiteErrors.PlanLimitExceeded(storageLimit.Reason ?? "The storage limit for the current plan has been reached."));
        }

        var id = Guid.NewGuid();
        var extension = MediaFilePolicy.GetExtension(command.MimeType);
        var fileName = $"{id:N}{extension}";
        var blobPath = $"{tenantId:N}/{command.WebsiteId?.ToString("N") ?? "library"}/{fileName}";
        var originalName = SafeFileName(command.OriginalName);
        var sanitizedAltText = string.IsNullOrWhiteSpace(command.AltText)
            ? string.Empty
            : SectionContentSanitizer.SanitizeText(command.AltText.Trim());
        var altText = sanitizedAltText.Length == 0 ? null : sanitizedAltText[..Math.Min(sanitizedAltText.Length, 255)];
        var urlPath = command.WebsiteId is null
            ? $"/api/sites/media/{id:D}/content"
            : $"/api/sites/public/media/{id:D}";
        var url = $"{command.PublicOrigin.TrimEnd('/')}{urlPath}";
        var mediaFile = MediaFile.Create(
            tenantId,
            command.WebsiteId,
            fileName,
            originalName,
            command.MimeType,
            command.Content.LongLength,
            blobPath,
            url,
            currentUser.UserId,
            altText,
            id: id);

        await blobStorage.UploadAsync(blobPath, command.MimeType, command.Content, cancellationToken);
        try
        {
            await repository.AddMediaFileAsync(mediaFile, cancellationToken);
            await repository.SaveChangesAsync(cancellationToken);
        }
        catch (Exception persistenceError)
        {
            try
            {
                await blobStorage.DeleteAsync(blobPath, CancellationToken.None);
            }
            catch (Exception cleanupError)
            {
                throw new AggregateException("Media metadata persistence and blob cleanup both failed.", persistenceError, cleanupError);
            }

            throw;
        }

        try
        {
            await planLimitService.RegisterUsageAsync(PlanLimit.StorageMb, sizeMb, cancellationToken);
        }
        catch (Exception usageError)
        {
            try
            {
                repository.RemoveMediaFile(mediaFile);
                await repository.SaveChangesAsync(CancellationToken.None);
                await blobStorage.DeleteAsync(blobPath, CancellationToken.None);
            }
            catch (Exception cleanupError)
            {
                throw new AggregateException("Media quota registration and media cleanup both failed.", usageError, cleanupError);
            }

            throw;
        }

        await auditLogger.LogAsync(
            new AuditEntry(
                AuditActions.MediaUploaded,
                "MediaFile",
                id.ToString(),
                new Dictionary<string, string>
                {
                    ["source"] = command.MimeType,
                    ["status"] = command.Content.LongLength.ToString(System.Globalization.CultureInfo.InvariantCulture)
                }),
            cancellationToken);

        return Result<MediaFileDto>.Success(GetMediaFilesHandler.ToDto(mediaFile));
    }

    private static string SafeFileName(string name)
    {
        // No path, markup or control characters (MediaUploadValidator, Tarea 15B).
        var safeName = MediaUploadValidator.SafeDisplayName(name);
        return string.IsNullOrWhiteSpace(safeName) ? "image" : safeName;
    }
}

public sealed class DeleteMediaFileHandler(
    ICurrentTenant currentTenant,
    ISitesRepository repository,
    ISitesBlobStorage blobStorage,
    IPlanLimitService planLimitService,
    IAuditLogger auditLogger) : ICommandHandler<DeleteMediaFileCommand, Result>
{
    private const long BytesPerMegabyte = 1024 * 1024;

    public async Task<Result> Handle(DeleteMediaFileCommand command, CancellationToken cancellationToken)
    {
        if (currentTenant.TenantId is not Guid tenantId || tenantId == Guid.Empty)
        {
            return Result.Failure(SiteErrors.TenantRequired);
        }

        var mediaFile = await repository.GetMediaFileAsync(command.MediaFileId, cancellationToken);
        if (mediaFile is null)
        {
            return Result.Failure(SiteErrors.MediaFileNotFound);
        }

        await using var backupStream = await blobStorage.OpenReadAsync(mediaFile.BlobPath, cancellationToken);
        using var buffer = new MemoryStream();
        await backupStream.CopyToAsync(buffer, cancellationToken);
        var backup = buffer.ToArray();

        await blobStorage.DeleteAsync(mediaFile.BlobPath, cancellationToken);
        try
        {
            repository.RemoveMediaFile(mediaFile);
            await repository.SaveChangesAsync(cancellationToken);
        }
        catch (Exception persistenceError)
        {
            try
            {
                await blobStorage.UploadAsync(mediaFile.BlobPath, mediaFile.MimeType, backup, CancellationToken.None);
            }
            catch (Exception restoreError)
            {
                throw new AggregateException("Media deletion persistence and blob restoration both failed.", persistenceError, restoreError);
            }

            throw;
        }

        var sizeMb = checked((int)Math.Max(1, (mediaFile.SizeBytes + BytesPerMegabyte - 1) / BytesPerMegabyte));
        try
        {
            await planLimitService.RegisterUsageAsync(PlanLimit.StorageMb, -sizeMb, cancellationToken);
        }
        catch (InvalidOperationException)
        {
        }
        catch (ArgumentOutOfRangeException)
        {
        }

        await auditLogger.LogAsync(
            new AuditEntry(
                AuditActions.MediaDeleted,
                "MediaFile",
                mediaFile.Id.ToString(),
                new Dictionary<string, string> { ["status"] = "deleted" }),
            cancellationToken);

        return Result.Success();
    }
}
