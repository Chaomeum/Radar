using Radar.Contracts;

namespace Radar.Sources;

/// <summary>What a scraper receives: the subject, the source settings and, for adverse media, the risk taxonomy.</summary>
public sealed record SourceQuery
{
    public required Guid SearchId { get; init; }
    public required Guid ResultId { get; init; }
    public required string TenantCode { get; init; }

    /// <summary>When the screening was requested.</summary>
    public required DateTimeOffset RequestedAt { get; init; }

    public required SubjectDescriptor Subject { get; init; }
    public required SourceDescriptor Source { get; init; }
    public required SourceSettings Settings { get; init; }
    public IReadOnlyList<RiskCategoryDescriptor> RiskTaxonomy { get; init; } = [];

    /// <summary>The last complete result of the subject in this source (ADR 0012, point 4); null when there is none to reuse.</summary>
    public PreviousResultDescriptor? Previous { get; init; }

    /// <summary>What this search reused from <see cref="Previous"/>, counted by <see cref="ReuseMetrics.Item"/> and logged when the search ends.</summary>
    public ReuseTally Reuse { get; } = new();

    public static SourceQuery From(SearchRequestedMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);
        return new SourceQuery
        {
            SearchId = message.SearchId,
            ResultId = message.ResultId,
            TenantCode = message.TenantCode,
            RequestedAt = message.RequestedAt,
            Subject = message.Subject,
            Source = message.Source,
            Settings = SourceSettings.From(message.Source.Settings),
            RiskTaxonomy = message.RiskTaxonomy ?? [],
            Previous = message.Previous,
        };
    }
}
