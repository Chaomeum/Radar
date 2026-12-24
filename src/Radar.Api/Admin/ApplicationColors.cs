using FvIntegrityAi.Chassis.Errors;

namespace Radar.Api.Admin;

/// <summary>
/// The curated palette of application colours. The API stores the key; the portal maps it to its own tones, and with no
/// key it derives a colour from the application code.
/// </summary>
public static class ApplicationColors
{
    /// <summary>The accepted keys, in the order the portal offers them.</summary>
    public static IReadOnlyList<string> Keys { get; } = ["navy", "burgundy", "forest", "plum", "teal", "umber"];

    /// <summary>The key as stored: trimmed and lowercased; null or blank clears it.</summary>
    /// <param name="value">What the administrator sent.</param>
    /// <returns>A key of <see cref="Keys"/>, or <see langword="null"/>.</returns>
    /// <exception cref="DomainException">The value is not a key of the palette (<c>APPLICATION_COLOR_INVALID</c>).</exception>
    public static string? Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var key = value.Trim().ToLowerInvariant();
        return Keys.Contains(key, StringComparer.Ordinal)
            ? key
            : throw new DomainException(RadarErrors.ApplicationColorInvalid, $"The colour must be one of: {string.Join(", ", Keys)}; null clears it.");
    }
}
