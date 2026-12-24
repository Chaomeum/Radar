namespace Radar.Sources.Sanctions;

/// <summary>Stored record of a FINRA BrokerCheck search.</summary>
/// <param name="Name">Name searched.</param>
/// <param name="Matches">Matches with disclosures.</param>
public sealed record FinraPayload(string Name, int Matches);
