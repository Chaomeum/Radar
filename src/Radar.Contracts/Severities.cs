namespace Radar.Contracts;

/// <summary>Severity of a finding.</summary>
public static class Severities
{
    public const string Low = "Low";
    public const string Medium = "Medium";
    public const string High = "High";

    /// <summary>Orders severities: High 3, Medium 2, Low 1, anything else 0.</summary>
    public static int Rank(string? severity) => severity switch
    {
        High => 3,
        Medium => 2,
        Low => 1,
        _ => 0,
    };

    /// <summary>The canonical severity for a text that may differ in case or padding, or <c>null</c> when it is none of them.</summary>
    public static string? Normalize(string? severity)
    {
        var value = severity?.Trim();
        foreach (var known in new[] { High, Medium, Low })
        {
            if (string.Equals(value, known, StringComparison.OrdinalIgnoreCase))
            {
                return known;
            }
        }

        return null;
    }
}
