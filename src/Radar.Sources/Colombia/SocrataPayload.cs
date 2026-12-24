namespace Radar.Sources.Colombia;

/// <summary>Payload of the Socrata sanctions sources (schema v1).</summary>
public sealed record SocrataPayload(
    string Source,
    string Endpoint,
    DateTimeOffset RetrievedAt,
    string NormalizedName,
    string? TaxId,
    double MinScore,
    IReadOnlyList<SocrataMatch> Matches);
