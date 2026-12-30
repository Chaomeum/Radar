using Radar.Contracts;
using Radar.Sources.Classification;

namespace Radar.Sources.AdverseMedia;

/// <summary>Detail of an adverse media search (<c>source_results.payload</c> of <c>AM</c>, schema version 1).</summary>
public sealed record AdverseMediaPayload
{
    public const int SchemaVersion = 1;

    /// <summary>Absent on historical payloads that cannot prove compatible search coverage.</summary>
    public string? CoverageKey { get; init; }

    /// <summary>News providers used, joined by "+", e.g. <c>BingNewsRss+GoogleNewsRss</c>.</summary>
    public required string Provider { get; init; }

    /// <summary>The search as sent to the provider: the name of the subject, without keywords.</summary>
    public required string Query { get; init; }

    public required AdverseMediaSubjectPayload Subject { get; init; }
    public required AdverseMediaSettingsPayload Settings { get; init; }

    /// <summary>Version of the configured classifier.</summary>
    public required string Classifier { get; init; }

    public required IReadOnlyList<AdverseMediaEditionPayload> Editions { get; init; }

    /// <summary>
    /// Some query of a provider failed (see <see cref="AdverseMediaEditionPayload.Error"/>), so articles may be missing and
    /// finding no adverse media is not conclusive.
    /// </summary>
    public bool IsPartial { get; init; }

    public bool RequiresContextReview => Articles.Any(article => article.ContextReviewReason is not null);

    /// <summary>Eligible articles or facts omitted by configured caps, distinct from provider failures.</summary>
    public int BeyondArticleLimit { get; init; }
    public int BeyondClassificationLimit { get; init; }
    public int BeyondFindingLimit { get; init; }
    public bool LimitReached => BeyondArticleLimit + BeyondClassificationLimit + BeyondFindingLimit > 0;

    /// <summary>Articles kept after removing duplicates and the ones older than <c>lookbackDays</c>.</summary>
    public required int ArticlesFound { get; init; }

    /// <summary>Articles not classified: see <see cref="AdverseMediaArticlePayload.DiscardReason"/>.</summary>
    public required int ArticlesDiscarded { get; init; }

    /// <summary>Articles whose page was downloaded.</summary>
    public required int ArticlesDownloaded { get; init; }

    public required int ArticlesClassified { get; init; }

    /// <summary>Distinct facts reported as adverse: syndicated copies and categories count once. Each fact gives a finding per category.</summary>
    public required int AdverseCount { get; init; }

    /// <summary>Facts of <see cref="AdverseCount"/> that are a conduct, i.e. not only a government/PEP link. Absent in older results.</summary>
    public int ConductCount { get; init; }

    /// <summary>Facts of <see cref="AdverseCount"/> whose categories are all government/PEP links. Absent in older results.</summary>
    public int GovernmentLinkCount { get; init; }

    /// <summary>The reported facts with every URL that repeats them. Absent in older results.</summary>
    public IReadOnlyList<AdverseMediaFactPayload> Facts { get; init; } = [];

    /// <summary>Every article found, classified or not, most recent first.</summary>
    public required IReadOnlyList<AdverseMediaArticlePayload> Articles { get; init; }

    public required DateTimeOffset RetrievedAt { get; init; }
}
