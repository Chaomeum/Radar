namespace Radar.Sources.AdverseMedia;

/// <summary>One-based coordinates in the queried editions and their parsed RSS pages.</summary>
public sealed record NewsAppearance(int Edition, int Page, int Position);
