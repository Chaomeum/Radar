using System.Text.Json.Serialization;

namespace Radar.Sources.Peru;

/// <summary>A field of the result page: its label and the values next to it.</summary>
/// <param name="Label">The label, as it appears on the page, with its trailing colon.</param>
/// <param name="Values">The texts that follow the label (several for tables).</param>
public sealed record SunatField(string Label, IReadOnlyList<string> Values);
