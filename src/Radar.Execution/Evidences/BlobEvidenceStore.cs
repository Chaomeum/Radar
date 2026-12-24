using System.Security.Cryptography;
using Azure.Identity;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using Microsoft.Extensions.Options;
using Radar.Contracts;
using Radar.Sources;

namespace Radar.Execution.Evidences;

/// <summary>Stores the evidences in Blob Storage (Azurite locally), with the SHA-256 of the content.</summary>
public sealed class BlobEvidenceStore(IOptions<EvidenceStorageOptions> options) : IEvidenceStore, IDisposable
{
    private readonly BlobContainerClient _container = CreateContainerClient(options.Value);
    private readonly SemaphoreSlim _creating = new(1, 1);
    private volatile bool _created;

    public static BlobContainerClient CreateContainerClient(EvidenceStorageOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var name = string.IsNullOrWhiteSpace(options.ContainerName) ? EvidenceStorageOptions.DefaultContainerName : options.ContainerName;
        if (!string.IsNullOrWhiteSpace(options.ServiceUri))
        {
            return new BlobServiceClient(new Uri(options.ServiceUri), new DefaultAzureCredential()).GetBlobContainerClient(name);
        }

        var connectionString = string.IsNullOrWhiteSpace(options.ConnectionString)
            ? EvidenceStorageOptions.DevelopmentConnectionString
            : options.ConnectionString;
        return new BlobContainerClient(connectionString, name);
    }

    public async Task<EvidenceMessage> SaveAsync(EvidenceLocation location, CapturedEvidence evidence, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(evidence);
        await EnsureContainerAsync(cancellationToken);

        var path = EvidencePaths.For(location, evidence.Kind);
        var hash = Convert.ToHexStringLower(SHA256.HashData(evidence.Content));
        var upload = new BlobUploadOptions
        {
            HttpHeaders = new BlobHttpHeaders { ContentType = EvidencePaths.ContentType(evidence.Kind) },
            Metadata = new Dictionary<string, string> { ["sha256"] = hash, ["kind"] = evidence.Kind },
        };

        await _container.GetBlobClient(path).UploadAsync(BinaryData.FromBytes(evidence.Content), upload, cancellationToken);
        return new EvidenceMessage { Kind = evidence.Kind, BlobPath = path, ContentHash = hash, SourceUrl = evidence.SourceUrl };
    }

    public void Dispose() => _creating.Dispose();

    private async Task EnsureContainerAsync(CancellationToken cancellationToken)
    {
        if (_created)
        {
            return;
        }

        await _creating.WaitAsync(cancellationToken);
        try
        {
            if (!_created)
            {
                await _container.CreateIfNotExistsAsync(PublicAccessType.None, cancellationToken: cancellationToken);
                _created = true;
            }
        }
        finally
        {
            _creating.Release();
        }
    }
}
