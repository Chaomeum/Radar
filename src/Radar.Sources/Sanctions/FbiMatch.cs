namespace Radar.Sources.Sanctions;

/// <summary>A wanted person of the FBI list that matches the subject.</summary>
public sealed record FbiMatch(
    string Name,
    IReadOnlyList<string> Aliases,
    IReadOnlyList<string> Subjects,
    string? Caution,
    string? Reward,
    IReadOnlyList<string> BirthDates,
    string? Status,
    DateOnly? PublishedOn,
    string Url,
    double Score);
