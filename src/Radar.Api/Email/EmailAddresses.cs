using System.Net.Mail;
using FvIntegrityAi.Chassis.Errors;

namespace Radar.Api.Email;

/// <summary>Validation and storage format of the recipient lists of a client.</summary>
public static class EmailAddresses
{
    /// <summary>Separator of the stored list; it cannot appear in a validated address.</summary>
    public const string Separator = ";";

    /// <summary>Validates, lower-cases and de-duplicates the addresses.</summary>
    /// <param name="addresses">What the client sent.</param>
    /// <param name="max">Most addresses allowed.</param>
    /// <returns>The clean list, in the order sent.</returns>
    public static IReadOnlyList<string> Validate(IReadOnlyList<string> addresses, int max)
    {
        ArgumentNullException.ThrowIfNull(addresses);
        var clean = new List<string>();
        foreach (var raw in addresses)
        {
            var value = raw?.Trim().ToLowerInvariant() ?? string.Empty;
            if (value.Length is 0 or > 320 || value.Contains(Separator, StringComparison.Ordinal) || !MailAddress.TryCreate(value, out var parsed) || parsed.Address != value || !parsed.Host.Contains('.', StringComparison.Ordinal))
            {
                throw CommonExceptions.InvalidField("notifyEmails", $"'{raw}' is not a valid email address.");
            }

            if (!clean.Contains(value))
            {
                clean.Add(value);
            }
        }

        if (clean.Count > max)
        {
            throw CommonExceptions.InvalidField("notifyEmails", $"At most {max} addresses are allowed.");
        }

        return clean;
    }

    /// <summary>The addresses of a stored list.</summary>
    /// <param name="stored">The column value; null when there are none.</param>
    public static IReadOnlyList<string> Split(string? stored) =>
        string.IsNullOrWhiteSpace(stored) ? [] : stored.Split(Separator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}
