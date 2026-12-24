using Radar.Sources.Classification;

namespace Radar.UnitTests.Classification;

/// <summary>
/// A labelled headline of the golden set of the taxonomy classifier. <paramref name="V1Wrong"/> marks the headlines that
/// <c>taxonomy-v1</c> classified differently from the expected verdict (the false positives that taxonomy-v2 fixes).
/// </summary>
internal sealed record GoldenHeadline(
    string Title,
    string Language,
    string Involvement,
    bool IsAdverse,
    RiskCategoryAssessment[] Categories,
    bool V1Wrong);
