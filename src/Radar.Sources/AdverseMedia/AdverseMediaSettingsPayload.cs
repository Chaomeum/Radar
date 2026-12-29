using Radar.Contracts;
using Radar.Sources.Classification;

namespace Radar.Sources.AdverseMedia;

/// <summary>The settings used in the search.</summary>
public sealed record AdverseMediaSettingsPayload
{
    public required int MaxPages { get; init; }
    public required bool FullText { get; init; }
    public required int LookbackDays { get; init; }

    /// <summary>Days of each date window of the Google News queries; 0 when Google was asked once without dates (also in payloads written before it existed).</summary>
    public int GoogleWindowDays { get; init; }

    public required int MaxArticles { get; init; }
    public required int MaxClassifications { get; init; }
    public required decimal MinMentionScore { get; init; }
    public required decimal MinRelevance { get; init; }
    public required int MaxFindings { get; init; }
}
