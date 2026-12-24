namespace Radar.Sources;

/// <summary>The address a source fetches when its settings do not name another one.</summary>
/// <param name="Code">Source code in <c>radar.sources</c>.</param>
/// <param name="Key">Settings key that holds the address.</param>
/// <param name="Value">The default the scraper uses when the key is absent.</param>
public sealed record SourceUrlDefault(string Code, string Key, string Value);
