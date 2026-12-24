namespace Radar.Sources.Colombia;

/// <summary>A sanction of SECOP I that matches the subject.</summary>
public sealed record SecopMatch(
    string Name,
    string? Document,
    string? Entity,
    string? Resolution,
    string? Contract,
    decimal? Amount,
    DateOnly? PublishedOn,
    string? ProcessUrl,
    double Score,
    string? MatchedDocument);
