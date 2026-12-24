using System.Globalization;

namespace Radar.Contracts;

/// <summary>
/// Which messages a consumer reads: its own schema version (N) and the previous one (N-1), so a producer can be deployed
/// before or after its consumer, and an <c>event-type</c> header that names the expected message.
/// </summary>
public static class MessageCompatibility
{
    /// <summary>The bytes of the message are not valid JSON for its contract.</summary>
    public const string Malformed = "malformed";

    /// <summary>The <c>event-type</c> header is missing or names another message.</summary>
    public const string WrongEventType = "event_type";

    /// <summary>The <c>schemaVersion</c> is neither N nor N-1.</summary>
    public const string UnsupportedVersion = "unsupported_version";

    /// <summary>Whether a consumer on <paramref name="current"/> reads a message of <paramref name="version"/>: N and N-1.</summary>
    /// <param name="version">The <c>schemaVersion</c> of the message.</param>
    /// <param name="current">The version this consumer is built for.</param>
    /// <returns>True when the consumer reads it.</returns>
    public static bool Accepts(int version, int current) => version >= Math.Max(1, current - 1) && version <= current;

    /// <summary>Checks the <c>event-type</c> header and the <c>schemaVersion</c> of a message.</summary>
    /// <param name="eventType">The value of the <c>event-type</c> header, or null when it is missing.</param>
    /// <param name="expectedEventType">The event type of the message this consumer reads at its current version, e.g. <see cref="EventTypes.SearchCompleted"/>.</param>
    /// <param name="schemaVersion">The <c>schemaVersion</c> of the message body.</param>
    /// <param name="current">The version this consumer is built for.</param>
    /// <returns>Null when the message is acceptable; otherwise the reason (one of the constants) and a text for the log.</returns>
    public static (string Reason, string Message)? Check(string? eventType, string expectedEventType, int schemaVersion, int current)
    {
        ArgumentException.ThrowIfNullOrEmpty(expectedEventType);
        var (name, _) = Split(expectedEventType);
        if (string.IsNullOrWhiteSpace(eventType))
        {
            return (WrongEventType, $"The event-type header is missing; expected {name}.v{current}.");
        }

        var (actualName, actualVersion) = Split(eventType);
        if (!string.Equals(actualName, name, StringComparison.Ordinal) || actualVersion is null)
        {
            return (WrongEventType, $"Unexpected event-type '{eventType}'; expected {name}.v{current}.");
        }

        if (!Accepts(actualVersion.Value, current) || !Accepts(schemaVersion, current))
        {
            return (UnsupportedVersion, $"Unsupported version (event-type '{eventType}', schemaVersion {schemaVersion}); this consumer reads v{Math.Max(1, current - 1)} to v{current}.");
        }

        return actualVersion.Value == schemaVersion
            ? null
            : (WrongEventType, $"The event-type '{eventType}' does not match schemaVersion {schemaVersion}.");
    }

    private static (string Name, int? Version) Split(string eventType)
    {
        var cut = eventType.LastIndexOf(".v", StringComparison.Ordinal);
        if (cut < 0 || !int.TryParse(eventType.AsSpan(cut + 2), NumberStyles.None, CultureInfo.InvariantCulture, out var version))
        {
            return (eventType, null);
        }

        return (eventType[..cut], version);
    }
}
