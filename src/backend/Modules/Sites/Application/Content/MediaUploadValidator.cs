using Buildy.BuildingBlocks.SharedKernel.Domain;
using Buildy.Modules.Sites.Application.Options;
using Buildy.Modules.Sites.Domain.Errors;

namespace Buildy.Modules.Sites.Application.Content;

/// <summary>A validated upload: the detected media type and a server-generated blob name.</summary>
public sealed record MediaUploadCheck(string ContentType, string Extension, string SafeFileName);

/// <summary>
/// Upload validation for Sites media (Tarea 15B), to be used by the media endpoint of Tarea 10.
/// Nothing the client says is trusted:
/// <list type="bullet">
/// <item><description>the size must be between 1 byte and <see cref="SitesOptions.MaxMediaFileSizeBytes"/>;</description></item>
/// <item><description>the type is detected from the file signature (magic bytes) and must be in <see cref="SitesOptions.AllowedMediaMimeTypes"/>;</description></item>
/// <item><description>the declared Content-Type and the file extension must agree with the detected type;</description></item>
/// <item><description>SVG, HTML and any other type are refused: SVG can carry script;</description></item>
/// <item><description>the stored name is generated on the server; the original name is only kept as plain text.</description></item>
/// </list>
/// </summary>
public static class MediaUploadValidator
{
    /// <summary>Bytes needed from the start of the file to detect its type.</summary>
    public const int HeaderLength = 12;

    public const int MaxOriginalNameLength = 200;

    private static readonly Dictionary<string, string[]> Extensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ["image/jpeg"] = [".jpg", ".jpeg"],
        ["image/png"] = [".png"],
        ["image/webp"] = [".webp"],
        ["image/gif"] = [".gif"]
    };

    public static Result<MediaUploadCheck> Validate(
        SitesOptions options,
        string? fileName,
        string? declaredContentType,
        long length,
        ReadOnlySpan<byte> header)
    {
        if (length <= 0)
        {
            return Fail("The file is empty.");
        }

        if (length > options.MaxMediaFileSizeBytes)
        {
            return Fail($"The file exceeds the maximum of {options.MaxMediaFileSizeBytes / (1024 * 1024)} MB.");
        }

        var detected = DetectContentType(header);
        if (detected is null || !options.AllowedMediaMimeTypes.Contains(detected, StringComparer.OrdinalIgnoreCase))
        {
            return Fail("Only JPG, PNG, WebP or GIF images are allowed.");
        }

        var declared = declaredContentType?.Split(';')[0].Trim();
        if (!string.IsNullOrEmpty(declared) &&
            !string.Equals(declared, detected, StringComparison.OrdinalIgnoreCase) &&
            !(detected == "image/jpeg" && string.Equals(declared, "image/jpg", StringComparison.OrdinalIgnoreCase)))
        {
            return Fail("The declared file type does not match its content.");
        }

        var extension = Path.GetExtension(fileName ?? string.Empty);
        if (!string.IsNullOrEmpty(extension) && !Extensions[detected].Contains(extension, StringComparer.OrdinalIgnoreCase))
        {
            return Fail("The file extension does not match its content.");
        }

        var storedExtension = Extensions[detected][0];
        return Result<MediaUploadCheck>.Success(
            new MediaUploadCheck(detected, storedExtension, $"{Guid.NewGuid():N}{storedExtension}"));
    }

    /// <summary>Original file name as display text: no path, no control characters, no markup, bounded.</summary>
    public static string SafeDisplayName(string? fileName)
    {
        // Markup first ("</b>" would otherwise look like a path), then the path, then control chars.
        var name = SectionContentSanitizer.SanitizeText(fileName ?? string.Empty);
        name = Path.GetFileName(name.Replace('\\', '/'));
        name = new string(name.Where(c => !char.IsControl(c)).ToArray()).Trim();
        return name.Length > MaxOriginalNameLength ? name[..MaxOriginalNameLength] : name;
    }

    /// <returns>The media type from the file signature, or null when it is not a supported image.</returns>
    public static string? DetectContentType(ReadOnlySpan<byte> header)
    {
        if (header.Length >= 3 && header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF)
        {
            return "image/jpeg";
        }

        if (header.StartsWith(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }))
        {
            return "image/png";
        }

        if (header.StartsWith("GIF87a"u8) || header.StartsWith("GIF89a"u8))
        {
            return "image/gif";
        }

        if (header.Length >= 12 && header[..4].SequenceEqual("RIFF"u8) && header[8..12].SequenceEqual("WEBP"u8))
        {
            return "image/webp";
        }

        return null;
    }

    private static Result<MediaUploadCheck> Fail(string message) =>
        Result<MediaUploadCheck>.Failure(SiteErrors.Validation(message));
}
