namespace Radar.Sources.Offshore;

/// <summary>Payload of ICIJ Offshore Leaks (schema v1).</summary>
public sealed record OffshorePayload(
    string Source,
    string Endpoint,
    DateTimeOffset RetrievedAt,
    string NormalizedName,
    double MinScore,
    IReadOnlyList<OffshoreMatch> Matches);
