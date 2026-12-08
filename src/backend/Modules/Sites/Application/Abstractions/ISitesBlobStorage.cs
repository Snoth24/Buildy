namespace Buildy.Modules.Sites.Application.Abstractions;

public interface ISitesBlobStorage
{
    Task UploadAsync(string blobPath, string contentType, byte[] content, CancellationToken cancellationToken);
    Task<Stream> OpenReadAsync(string blobPath, CancellationToken cancellationToken);
    Task DeleteAsync(string blobPath, CancellationToken cancellationToken);
}
