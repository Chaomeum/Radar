using Radar.Contracts;
using Radar.Sources.Matching;

namespace Radar.Sources.Sanctions;

/// <summary>A possible match of the subject in a list.</summary>
/// <param name="Entry">The matched entry.</param>
/// <param name="MatchedName">The name of the entry (primary or alias) that was closest to the subject.</param>
/// <param name="NameScore">Name similarity, from 0 to 100.</param>
/// <param name="MatchedDocument">The subject's document, when it appears in the entry.</param>
/// <param name="Score">Final score: 100 when the document matches, otherwise the name score.</param>
/// <param name="Kind">How it matched.</param>
public sealed record SanctionsMatch(SanctionsEntry Entry, string MatchedName, double NameScore, string? MatchedDocument, double Score, SanctionsMatchKind Kind);
