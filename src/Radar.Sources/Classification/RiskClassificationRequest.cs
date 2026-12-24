using Radar.Contracts;

namespace Radar.Sources.Classification;

/// <summary>Input of the classifier: the date of the screening, the subject, the article and the risk categories.</summary>
public sealed record RiskClassificationRequest
{
    /// <summary>Date of the screening request; the five years of the criteria are counted up to it.</summary>
    public required DateOnly ScreeningDate { get; init; }

    public required ClassificationSubject Subject { get; init; }
    public required ClassificationArticle Article { get; init; }

    /// <summary>The taxonomy of the database, used by the classifier without AI.</summary>
    public required IReadOnlyList<RiskCategoryDescriptor> Categories { get; init; }
}
