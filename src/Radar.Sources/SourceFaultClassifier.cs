using System.Net;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Text.RegularExpressions;
using Radar.Contracts;
using Radar.Sources.Web;

namespace Radar.Sources;

/// <summary>
/// Decides whose fault a failed attempt was from the evidence it left: the exception chain, the HTTP status, the error text
/// of the browser or the error code of the scraper. It reads exception types and error enums, never messages, so what it
/// returns is safe to store.
/// </summary>
public static partial class SourceFaultClassifier
{
    /// <summary>Classifies an exception and its inner exceptions; null when none of them says anything about the network or the source.</summary>
    public static SourceFault? Classify(Exception? exception)
    {
        if (exception is null)
        {
            return null;
        }

        var chain = Chain(exception);
        foreach (var current in chain)
        {
            var specific = current switch
            {
                SafeWebFetcher.BlockedAddressException => new SourceFault(SourceFaultKinds.Ours, SourceCallPhases.Dns, nameof(SafeWebFetcher.BlockedAddressException)),
                SocketException socket => FromSocket(socket.SocketErrorCode),
                AuthenticationException => new SourceFault(SourceFaultKinds.Tls, SourceCallPhases.Tls, nameof(AuthenticationException)),
                TimeoutException => new SourceFault(SourceFaultKinds.Network, SourceCallPhases.Connect, nameof(TimeoutException)),
                _ => null,
            };
            if (specific is not null)
            {
                return specific;
            }
        }

        foreach (var current in chain)
        {
            if (current is HttpRequestException http && FromHttpRequestError(http.HttpRequestError) is { } fault)
            {
                return fault;
            }
        }

        return null;
    }

    /// <summary>The fault of an HTTP status the source answered with.</summary>
    public static SourceFault FromHttpStatus(int status)
    {
        var kind = status switch
        {
            401 or 403 or 429 => SourceFaultKinds.Blocked,
            408 or >= 500 => SourceFaultKinds.SourceDown,
            >= 400 => SourceFaultKinds.Changed,
            _ => SourceFaultKinds.Unknown,
        };
        return new SourceFault(kind, SourceCallPhases.Response, $"HttpStatus:{status}");
    }

    /// <summary>The fault behind a Playwright error, from the <c>net::ERR_*</c> name it carries; null when it carries none.</summary>
    public static SourceFault? FromBrowserError(string? message)
    {
        if (message is null || BrowserErrorName().Match(message) is not { Success: true } match)
        {
            return null;
        }

        var name = match.Groups["name"].Value;
        var type = $"PlaywrightException:{name}";
        return name switch
        {
            "ERR_NAME_NOT_RESOLVED" or "ERR_NAME_RESOLUTION_FAILED" => new SourceFault(SourceFaultKinds.Network, SourceCallPhases.Dns, type),
            "ERR_INTERNET_DISCONNECTED" or "ERR_NETWORK_CHANGED" or "ERR_ADDRESS_UNREACHABLE" or "ERR_CONNECTION_TIMED_OUT" or "ERR_TIMED_OUT"
                or "ERR_NETWORK_ACCESS_DENIED" => new SourceFault(SourceFaultKinds.Network, SourceCallPhases.Connect, type),
            _ when name.StartsWith("ERR_PROXY_", StringComparison.Ordinal) || name.StartsWith("ERR_TUNNEL_", StringComparison.Ordinal)
                => new SourceFault(SourceFaultKinds.Network, SourceCallPhases.Connect, type),
            "ERR_CONNECTION_REFUSED" => new SourceFault(SourceFaultKinds.SourceDown, SourceCallPhases.Connect, type),
            "ERR_CONNECTION_RESET" or "ERR_CONNECTION_CLOSED" or "ERR_CONNECTION_ABORTED" or "ERR_EMPTY_RESPONSE" or "ERR_HTTP2_PROTOCOL_ERROR"
                => new SourceFault(SourceFaultKinds.SourceDown, SourceCallPhases.Request, type),
            _ when name.StartsWith("ERR_CERT_", StringComparison.Ordinal) || name.StartsWith("ERR_SSL_", StringComparison.Ordinal) || name == "ERR_BAD_SSL_CLIENT_AUTH_CERT"
                => new SourceFault(SourceFaultKinds.Tls, SourceCallPhases.Tls, type),
            _ => new SourceFault(SourceFaultKinds.Unknown, null, type),
        };
    }

    /// <summary>What an error code says by itself, for the scrapers that do not report a fault.</summary>
    public static SourceFault ForErrorCode(string? code) => code switch
    {
        SearchErrorCodes.ParseError => new SourceFault(SourceFaultKinds.Changed, SourceCallPhases.Parse),
        SearchErrorCodes.AntiBotChallenge or SearchErrorCodes.CaptchaRequired or SearchErrorCodes.ConsultantIdentityRequired or SearchErrorCodes.RateLimited
            => new SourceFault(SourceFaultKinds.Blocked, SourceCallPhases.Response),
        SearchErrorCodes.Timeout => new SourceFault(SourceFaultKinds.Unknown, SourceCallPhases.Request),
        SearchErrorCodes.SourceUnavailable => new SourceFault(SourceFaultKinds.Unknown),
        _ => new SourceFault(SourceFaultKinds.Ours),
    };

    private static List<Exception> Chain(Exception exception)
    {
        var chain = new List<Exception>();
        for (var current = exception; current is not null && chain.Count < 8; current = current.InnerException)
        {
            chain.Add(current);
        }

        return chain;
    }

    private static SourceFault FromSocket(SocketError error)
    {
        var type = $"{nameof(SocketException)}:{error}";
        return error switch
        {
            SocketError.HostNotFound or SocketError.TryAgain or SocketError.NoData => new SourceFault(SourceFaultKinds.Network, SourceCallPhases.Dns, type),
            SocketError.ConnectionRefused => new SourceFault(SourceFaultKinds.SourceDown, SourceCallPhases.Connect, type),
            SocketError.ConnectionReset or SocketError.ConnectionAborted or SocketError.Shutdown or SocketError.Disconnecting
                => new SourceFault(SourceFaultKinds.SourceDown, SourceCallPhases.Request, type),
            SocketError.NetworkUnreachable or SocketError.HostUnreachable or SocketError.NetworkDown or SocketError.TimedOut
                or SocketError.AddressNotAvailable or SocketError.AccessDenied or SocketError.HostDown
                => new SourceFault(SourceFaultKinds.Network, SourceCallPhases.Connect, type),
            _ => new SourceFault(SourceFaultKinds.Unknown, SourceCallPhases.Connect, type),
        };
    }

    private static SourceFault? FromHttpRequestError(HttpRequestError error)
    {
        var type = $"{nameof(HttpRequestException)}:{error}";
        return error switch
        {
            HttpRequestError.NameResolutionError => new SourceFault(SourceFaultKinds.Network, SourceCallPhases.Dns, type),
            HttpRequestError.ConnectionError => new SourceFault(SourceFaultKinds.Network, SourceCallPhases.Connect, type),
            HttpRequestError.ProxyTunnelError => new SourceFault(SourceFaultKinds.Network, SourceCallPhases.Connect, type),
            HttpRequestError.SecureConnectionError => new SourceFault(SourceFaultKinds.Tls, SourceCallPhases.Tls, type),
            HttpRequestError.InvalidResponse or HttpRequestError.ResponseEnded => new SourceFault(SourceFaultKinds.SourceDown, SourceCallPhases.Response, type),
            _ => null,
        };
    }

    [GeneratedRegex(@"net::(?<name>ERR_[A-Z0-9_]+)", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 200)]
    private static partial Regex BrowserErrorName();
}
