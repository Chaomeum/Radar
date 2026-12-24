using Radar.Api.Domain.Screening;
using Radar.Contracts;

namespace Radar.Api.Infrastructure.Persistence;

/// <summary>A file kept as evidence of a result (screenshot, PDF or HTML), stored in Blob Storage.</summary>
public sealed class Evidence
{
    public Guid Id { get; set; }

    public Guid TenantId { get; set; }

    public Guid SourceResultId { get; set; }

    public int Ordinal { get; set; }

    public required string Kind { get; set; }

    public required string BlobPath { get; set; }

    public required string ContentHash { get; set; }

    public string? SourceUrl { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}
