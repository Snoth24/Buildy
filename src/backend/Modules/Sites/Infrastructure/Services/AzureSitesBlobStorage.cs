using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using Buildy.Modules.Sites.Application.Abstractions;
using Buildy.Modules.Sites.Application.Options;

namespace Buildy.Modules.Sites.Infrastructure.Services;

public sealed class AzureSitesBlobStorage(
    BlobServiceClient blobServiceClient,
    SitesOptions options) : ISitesBlobStorage
{
    public async Task UploadAsync(
        string blobPath,
        string contentType,
        byte[] content,
        CancellationToken cancellationToken)
    {
        var container = blobServiceClient.GetBlobContainerClient(options.BlobContainerName);
        await container.CreateIfNotExistsAsync(PublicAccessType.None, cancellationToken: cancellationToken);
        var blob = container.GetBlobClient(blobPath);
        await blob.UploadAsync(
            BinaryData.FromBytes(content),
            new BlobUploadOptions
            {
                HttpHeaders = new BlobHttpHeaders { ContentType = contentType }
            },
            cancellationToken);
    }

    public Task<Stream> OpenReadAsync(string blobPath, CancellationToken cancellationToken) =>
        blobServiceClient
            .GetBlobContainerClient(options.BlobContainerName)
            .GetBlobClient(blobPath)
            .OpenReadAsync(cancellationToken: cancellationToken);

    public async Task DeleteAsync(string blobPath, CancellationToken cancellationToken)
    {
        await blobServiceClient
            .GetBlobContainerClient(options.BlobContainerName)
            .GetBlobClient(blobPath)
            .DeleteIfExistsAsync(cancellationToken: cancellationToken);
    }
}
