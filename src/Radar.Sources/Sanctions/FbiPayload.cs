namespace Radar.Sources.Sanctions;

/// <summary>Payload of FBI (schema v1).</summary>
public sealed record FbiPayload(
    string Source,
    string Endpoint,
    DateTimeOffset RetrievedAt,
    string NormalizedName,
    double MinScore,
    IReadOnlyList<FbiMatch> Matches);
