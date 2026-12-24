namespace Radar.Sources.Sanctions;

/// <summary>Stored record of a PCAOB disciplinary order search.</summary>
/// <param name="Name">Name searched.</param>
/// <param name="Matches">Orders that name the subject.</param>
public sealed record PcaobPayload(string Name, int Matches);
