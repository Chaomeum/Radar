using Radar.Contracts;

namespace Radar.Sources.Classification;

/// <summary>Output of the classifier.</summary>
public sealed record RiskClassification
{
    public required bool IsAboutSubject { get; init; }

    /// <summary>How sure it is that the article talks about the subject, from 0 to 1.</summary>
    public required decimal Relevance { get; init; }

    public required bool IsAdverse { get; init; }
    public IReadOnlyList<RiskCategoryAssessment> Categories { get; init; } = [];

    /// <summary>One of <see cref="Involvements"/>.</summary>
    public required string Involvement { get; init; }

    /// <summary>Date of the facts, when the article gives it.</summary>
    public DateOnly? EventDate { get; init; }

    public string? Summary { get; init; }

    /// <summary>Literal quote of the title or of the fragments; null when the classifier gave none that could be verified.</summary>
    public string? EvidenceQuote { get; init; }

    /// <summary>Version of the classifier that produced this result (the fallback one, if there was a fallback).</summary>
    public required string ClassifierVersion { get; init; }

    /// <summary>Why the configured classifier was not used, e.g. <c>content_filter</c>; null when it was.</summary>
    public string? FallbackReason { get; init; }

    /// <summary>The most severe category, or null when there is none.</summary>
    public RiskCategoryAssessment? MostSevere =>
        Categories.OrderByDescending(category => Severities.Rank(category.Severity)).FirstOrDefault();
}
