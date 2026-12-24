namespace Radar.Sources.Offshore;

/// <summary>A node of the Offshore Leaks database that matches the subject.</summary>
public sealed record OffshoreMatch(string Id, string Name, string? Role, string? Description, double Score, string Url);
