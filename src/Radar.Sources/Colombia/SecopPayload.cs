namespace Radar.Sources.Colombia;

/// <summary>Payload of SECOP (schema v1).</summary>
public sealed record SecopPayload(
    string Source,
    string Endpoint,
    DateTimeOffset RetrievedAt,
    string NormalizedName,
    string? TaxId,
    double MinScore,
    IReadOnlyList<SecopMatch> Matches);
