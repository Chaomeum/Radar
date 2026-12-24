using Radar.Api.Domain.Screening;
using Radar.Contracts;

namespace Radar.Api.Infrastructure.Persistence;

/// <summary>The search of one subject in one source.</summary>
public sealed class SourceSearch
{
    public Guid Id { get; set; }

    public Guid TenantId { get; set; }

    public Guid ScreeningRequestId { get; set; }

    public Guid ScreeningSubjectId { get; set; }

    public Guid SubjectId { get; set; }

    public Guid SourceId { get; set; }

    /// <summary>The result it produced or reused from the cache; assigned when the search is planned.</summary>
    public Guid? SourceResultId { get; set; }

    public SearchStatus Status { get; set; }

    public bool FromCache { get; set; }

    public int Attempts { get; set; }

    public int? DurationMs { get; set; }

    public string? ErrorCode { get; set; }

    public string? ErrorMessage { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset? StartedAt { get; set; }

    public DateTimeOffset? CompletedAt { get; set; }

    public Source? Source { get; set; }
}
