using Radar.Api.Domain.Screening;
using Radar.Contracts;

namespace Radar.Api.Infrastructure.Persistence;

/// <summary>What a source answered for a subject. The detail of the source goes in <see cref="Payload"/>.</summary>
public sealed class SourceResult
{
    public Guid Id { get; set; }

    public Guid TenantId { get; set; }

    public Guid SubjectId { get; set; }

    public Guid SourceId { get; set; }

    public Guid SourceSearchId { get; set; }

    public bool HasMatches { get; set; }

    public int MatchCount { get; set; }

    public string? Summary { get; set; }

    /// <summary>JSON of the source, with the schema version in <see cref="PayloadSchemaVersion"/>.</summary>
    public required string Payload { get; set; }

    public int PayloadSchemaVersion { get; set; }

    public DateTimeOffset RetrievedAt { get; set; }

    /// <summary>Until when the result is reused for the same subject and source of the tenant; a partial result is never reused.</summary>
    public DateTimeOffset ExpiresAt { get; set; }

    /// <summary>The source answered only in part; stored with <see cref="ExpiresAt"/> equal to <see cref="RetrievedAt"/>.</summary>
    public bool IsPartial { get; set; }

    public List<Finding> Findings { get; set; } = [];

    public List<Evidence> Evidences { get; set; } = [];
}
