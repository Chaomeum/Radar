using Radar.Api.Domain.Screening;
using Radar.Contracts;

namespace Radar.Api.Infrastructure.Persistence;

/// <summary>A normalized finding of a result.</summary>
public sealed class Finding
{
    public Guid Id { get; set; }

    public Guid TenantId { get; set; }

    public Guid SourceResultId { get; set; }

    public Guid SourceId { get; set; }

    public int Ordinal { get; set; }

    public required string FindingType { get; set; }

    public string? RiskCategory { get; set; }

    public string? Severity { get; set; }

    public string? Criterion { get; set; }

    public string? Involvement { get; set; }

    public string? ClassifierVersion { get; set; }

    public decimal? Relevance { get; set; }

    public string? MatchedName { get; set; }

    public string? MatchedDocument { get; set; }

    public decimal? Score { get; set; }

    public required string Description { get; set; }

    public DateOnly? EventDate { get; set; }

    public decimal? Amount { get; set; }

    public string? Url { get; set; }
}
