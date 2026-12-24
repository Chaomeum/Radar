using Radar.Contracts;
using Radar.Sources.Classification;

namespace Radar.Sources.AdverseMedia;

/// <summary>The output of <see cref="IRiskClassifier"/> for one article.</summary>
public sealed record AdverseMediaClassificationPayload
{
    public required bool IsAboutSubject { get; init; }
    public required decimal Relevance { get; init; }
    public required bool IsAdverse { get; init; }
    public IReadOnlyList<RiskCategoryAssessment> Categories { get; init; } = [];
    public required string Involvement { get; init; }
    public DateOnly? EventDate { get; init; }
    public string? Summary { get; init; }
    public string? EvidenceQuote { get; init; }
    public required string ClassifierVersion { get; init; }
    public string? FallbackReason { get; init; }

    public static AdverseMediaClassificationPayload From(RiskClassification classification)
    {
        ArgumentNullException.ThrowIfNull(classification);
        return new AdverseMediaClassificationPayload
        {
            IsAboutSubject = classification.IsAboutSubject,
            Relevance = classification.Relevance,
            IsAdverse = classification.IsAdverse,
            Categories = classification.Categories,
            Involvement = classification.Involvement,
            EventDate = classification.EventDate,
            Summary = classification.Summary,
            EvidenceQuote = classification.EvidenceQuote,
            ClassifierVersion = classification.ClassifierVersion,
            FallbackReason = classification.FallbackReason,
        };
    }

    /// <summary>The classification as the classifier gave it, read back from a stored payload.</summary>
    public RiskClassification ToClassification() => new()
    {
        IsAboutSubject = IsAboutSubject,
        Relevance = Relevance,
        IsAdverse = IsAdverse,
        Categories = Categories,
        Involvement = Involvement,
        EventDate = EventDate,
        Summary = Summary,
        EvidenceQuote = EvidenceQuote,
        ClassifierVersion = ClassifierVersion,
        FallbackReason = FallbackReason,
    };
}
