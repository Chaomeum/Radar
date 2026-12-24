namespace Radar.Sources.Colombia;

/// <summary>A row of a Socrata sanctions dataset that matches the subject.</summary>
public sealed record SocrataMatch(
    string Name,
    string? Document,
    string? Reference,
    decimal? Amount,
    DateOnly? EventDate,
    IReadOnlyDictionary<string, string> Details,
    double Score,
    string? MatchedDocument);
