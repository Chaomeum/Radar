using Azure;
using Azure.Identity;
using Azure.Storage.Blobs;
using Microsoft.Extensions.Options;

namespace Radar.Api.Infrastructure.Evidences;

/// <summary>Reads the evidences from Blob Storage (Azurite in local development).</summary>
public sealed class BlobEvidenceReader(IOptions<EvidenceStorageOptions> options) : IEvidenceReader
{
    private readonly Lazy<BlobContainerClient> _container = new(() => CreateContainerClient(options.Value));

    public async Task<EvidenceContent?> OpenAsync(string blobPath, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(blobPath);
        try
        {
            var download = await _container.Value.GetBlobClient(blobPath).DownloadStreamingAsync(cancellationToken: cancellationToken);
            return new EvidenceContent(download.Value.Content, download.Value.Details.ContentType);
        }
        catch (RequestFailedException exception) when (exception.Status == 404)
        {
            return null;
        }
    }

    internal static BlobContainerClient CreateContainerClient(EvidenceStorageOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var containerName = string.IsNullOrWhiteSpace(options.ContainerName) ? EvidenceStorageOptions.DefaultContainerName : options.ContainerName;
        if (options.ServiceUri is not null)
        {
            return new BlobServiceClient(options.ServiceUri, new DefaultAzureCredential()).GetBlobContainerClient(containerName);
        }

        return new BlobContainerClient(string.IsNullOrWhiteSpace(options.ConnectionString) ? "UseDevelopmentStorage=true" : options.ConnectionString, containerName);
    }
}
