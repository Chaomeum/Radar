namespace Radar.Sources.Sanctions;

/// <summary>Stored record of an official gazette search.</summary>
/// <param name="Name">Name searched.</param>
/// <param name="Matches">Norms that name the subject.</param>
public sealed record GacetaPayload(string Name, int Matches);
