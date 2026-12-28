namespace Radar.Api.Monitoring;

/// <summary>The findings of a screening and the sources that answered it.</summary>
/// <param name="Findings">Every finding of the sources that answered.</param>
/// <param name="AnsweredSources">Codes of the sources whose search completed; a finding can only be called resolved where its source answered again.</param>
/// <param name="PartialSources">Sources that returned usable findings but cannot establish that a missing finding was resolved.</param>
public sealed record FindingsSnapshot(IReadOnlyList<FindingFact> Findings, IReadOnlySet<string> AnsweredSources, IReadOnlySet<string>? PartialSources = null);
