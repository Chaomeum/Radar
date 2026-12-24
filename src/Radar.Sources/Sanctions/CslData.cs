namespace Radar.Sources.Sanctions;

/// <summary>The entries of the Consolidated Screening List, grouped by the name of the list each one belongs to.</summary>
/// <param name="EntriesBySource">Entries by list name, as <c>source</c> comes in the feed.</param>
/// <param name="PublishedAt">When the feed says it was last updated.</param>
public sealed record CslData(IReadOnlyDictionary<string, IReadOnlyList<SanctionsEntry>> EntriesBySource, DateTimeOffset? PublishedAt);
