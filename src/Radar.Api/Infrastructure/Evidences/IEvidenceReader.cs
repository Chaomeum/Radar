using Azure;
using Azure.Identity;
using Azure.Storage.Blobs;
using Microsoft.Extensions.Options;

namespace Radar.Api.Infrastructure.Evidences;

/// <summary>Reads the evidence files the workers stored.</summary>
public interface IEvidenceReader
{
    /// <summary>The file at <paramref name="blobPath"/>, or null when it does not exist.</summary>
    Task<EvidenceContent?> OpenAsync(string blobPath, CancellationToken cancellationToken);
}
