namespace Radar.Contracts;

/// <summary>A normalized finding: the common fields to filter and report without reading the payload.</summary>
public sealed record FindingMessage
{
    /// <summary>One of <see cref="FindingTypes"/>.</summary>
    public required string FindingType { get; init; }

    /// <summary>Main risk category (code of the taxonomy), when there is one.</summary>
    public string? RiskCategory { get; init; }

    /// <summary>One of <see cref="Severities"/>.</summary>
    public string? Severity { get; init; }

    /// <summary>Criterion of the EY risk map that gives the severity, e.g. <c>7(c)</c>; null when the classifier gives none.</summary>
    public string? Criterion { get; init; }

    /// <summary>One of <see cref="Involvements"/>: the role of the subject in the news.</summary>
    public string? Involvement { get; init; }

    /// <summary>Classifier that produced the finding, e.g. <c>taxonomy-v1</c>.</summary>
    public string? ClassifierVersion { get; init; }

    /// <summary>How sure it is that the finding is about the subject, from 0 to 1.</summary>
    public decimal? Relevance { get; init; }

    public string? MatchedName { get; init; }
    public string? MatchedDocument { get; init; }

    /// <summary>Name similarity, from 0 to 100.</summary>
    public decimal? Score { get; init; }

    public required string Description { get; init; }
    public DateOnly? EventDate { get; init; }
    public decimal? Amount { get; init; }
    public string? Url { get; init; }
}
