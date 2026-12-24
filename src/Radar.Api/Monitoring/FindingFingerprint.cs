using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Radar.Api.Monitoring;

/// <summary>Identifies a finding across screenings, so the same record reported twice is the same finding and a new one is new.</summary>
public static class FindingFingerprint
{
    /// <summary>
    /// SHA-256 (hex, 16 characters) of the source, type, matched name and document, event date and the url, or the description when the
    /// source gives no url. Severity, score and classifier version are left out: they can change for the same finding.
    /// </summary>
    /// <param name="source">Code of the source.</param>
    /// <param name="type">Type of the finding.</param>
    /// <param name="matchedName">Name the source matched.</param>
    /// <param name="matchedDocument">Document the source matched.</param>
    /// <param name="eventDate">Date of the event.</param>
    /// <param name="url">Url of the record.</param>
    /// <param name="description">Description of the finding.</param>
    /// <returns>The fingerprint.</returns>
    public static string Compute(string source, string type, string? matchedName, string? matchedDocument, DateOnly? eventDate, string? url, string description)
    {
        var text = string.Join(
            '|',
            Normalize(source),
            Normalize(type),
            Normalize(matchedName),
            Normalize(matchedDocument),
            eventDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? string.Empty,
            string.IsNullOrWhiteSpace(url) ? Normalize(description) : Normalize(url));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..16];
    }

    private static string Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value) ? string.Empty : string.Join(' ', value.Trim().ToUpperInvariant().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}
