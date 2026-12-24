using System.Diagnostics.CodeAnalysis;
using System.Net;

namespace Radar.Sources.Web;

/// <summary>Why <see cref="SafeWebFetcher"/> did not return a page.</summary>
public static class WebFetchErrors
{
    /// <summary>Not an absolute http or https address.</summary>
    public const string InvalidUrl = "invalid_url";

    /// <summary>The host resolves to a private, loopback, link-local or reserved address.</summary>
    public const string BlockedAddress = "blocked_address";

    /// <summary>The response is not <c>text/html</c>.</summary>
    public const string NotHtml = "not_html";

    /// <summary>The body is larger than <see cref="SafeWebFetcher.MaxBytes"/>.</summary>
    public const string TooLarge = "too_large";

    public const string Timeout = "timeout";
    public const string TooManyRedirects = "too_many_redirects";

    /// <summary>DNS, TCP or TLS failure.</summary>
    public const string Connection = "connection";

    /// <summary>An HTTP error, e.g. <c>http_403</c> for a paywall or an anti-bot page.</summary>
    public static string Http(HttpStatusCode status) => $"http_{(int)status}";
}
