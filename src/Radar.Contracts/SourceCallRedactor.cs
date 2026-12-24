using System.Text.RegularExpressions;

namespace Radar.Contracts;

/// <summary>
/// Makes text safe to store in the call log: a URL is reduced to its host (no path, query or credentials), e-mail
/// addresses and long digit runs (tax ids, documents, phones) are masked, and the result is cut to
/// <see cref="MaxDetailLength"/> characters.
/// </summary>
public static partial class SourceCallRedactor
{
    public const int MaxDetailLength = 300;

    /// <summary>The most events kept per search.</summary>
    public const int MaxEventsPerSearch = 50;

    /// <summary>The redacted text, or null when there is nothing to keep.</summary>
    public static string? Detail(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var redacted = UrlPattern().Replace(text, match => HostOf(match.Value) ?? "[url]");
        redacted = EmailPattern().Replace(redacted, "[email]");
        redacted = DigitsPattern().Replace(redacted, "[number]");
        redacted = WhitespacePattern().Replace(redacted, " ").Trim();
        return redacted.Length <= MaxDetailLength ? redacted : redacted[..(MaxDetailLength - 3)] + "...";
    }

    /// <summary>The longest <c>ExceptionType</c> kept.</summary>
    public const int MaxExceptionTypeLength = 100;

    /// <summary>One of <see cref="SourceFaultKinds"/>; anything else a worker sends becomes <see cref="SourceFaultKinds.Unknown"/>, and null stays null.</summary>
    public static string? FaultKind(string? kind) =>
        kind is null ? null : KnownFaultKinds.Contains(kind) ? kind : SourceFaultKinds.Unknown;

    /// <summary>One of <see cref="SourceCallPhases"/>, or null.</summary>
    public static string? Phase(string? phase) => phase is not null && KnownPhases.Contains(phase) ? phase : null;

    /// <summary>A type name with an optional error name (<c>SocketException:HostNotFound</c>); null when it holds anything else, so a message cannot slip in.</summary>
    public static string? ExceptionType(string? type) =>
        type is { Length: > 0 and <= MaxExceptionTypeLength } && ExceptionTypePattern().IsMatch(type) ? type : null;

    /// <summary>The host of <paramref name="url"/> in lower case, or null when it is not an absolute http(s) URL.</summary>
    public static string? HostOf(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https" ? uri.Host.ToLowerInvariant() : null;

    private static readonly HashSet<string> KnownFaultKinds =
    [
        SourceFaultKinds.SourceDown, SourceFaultKinds.Network, SourceFaultKinds.Tls, SourceFaultKinds.Blocked,
        SourceFaultKinds.Changed, SourceFaultKinds.Ours, SourceFaultKinds.Unknown,
    ];

    private static readonly HashSet<string> KnownPhases =
    [
        SourceCallPhases.Dns, SourceCallPhases.Connect, SourceCallPhases.Tls, SourceCallPhases.Request, SourceCallPhases.Response, SourceCallPhases.Parse,
    ];

    [GeneratedRegex(@"^[A-Za-z0-9_.-]+(:[A-Za-z0-9_.-]+)?$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 200)]
    private static partial Regex ExceptionTypePattern();

    [GeneratedRegex(@"https?://[^\s'""<>)\]]+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 200)]
    private static partial Regex UrlPattern();

    [GeneratedRegex(@"[^\s@<>]+@[^\s@<>]+\.[^\s@<>]+", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 200)]
    private static partial Regex EmailPattern();

    [GeneratedRegex(@"\d{6,}", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 200)]
    private static partial Regex DigitsPattern();

    [GeneratedRegex(@"\s+", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 200)]
    private static partial Regex WhitespacePattern();
}
