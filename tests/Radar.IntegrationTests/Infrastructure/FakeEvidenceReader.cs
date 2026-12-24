using Radar.Api.Infrastructure.Evidences;

namespace Radar.IntegrationTests.Infrastructure;

/// <summary>Serves a tiny HTML file for any path, so the tests need no Blob Storage.</summary>
public sealed class FakeEvidenceReader : IEvidenceReader
{
    public Task<EvidenceContent?> OpenAsync(string blobPath, CancellationToken cancellationToken) =>
        Task.FromResult<EvidenceContent?>(new EvidenceContent(new MemoryStream("<html></html>"u8.ToArray()), "text/html"));
}
