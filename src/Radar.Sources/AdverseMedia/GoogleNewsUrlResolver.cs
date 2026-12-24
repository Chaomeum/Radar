using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;

namespace Radar.Sources.AdverseMedia;

/// <summary>
/// Finds the address of an article behind a Google News link. The link only carries an identifier; the address comes
/// from the same endpoint the Google News page uses. Any failure leaves the address unknown, never fails the search.
/// </summary>
public sealed partial class GoogleNewsUrlResolver
{
    private readonly ILogger<GoogleNewsUrlResolver> _logger;

    public GoogleNewsUrlResolver(ILogger<GoogleNewsUrlResolver> logger)
    {
        _logger = logger;
    }

    /// <summary>The address of the article, or null if it could not be resolved.</summary>
    public async Task<string?> ResolveAsync(HttpClient client, Uri baseUri, string link, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(baseUri);
        ArgumentNullException.ThrowIfNull(link);

        try
        {
            var id = ArticleId(link);
            if (id is null)
            {
                return null;
            }

            var origin = baseUri.GetLeftPart(UriPartial.Authority);
            var page = await SourceHttp.GetTextAsync(client, new Uri($"{origin}/rss/articles/{Uri.EscapeDataString(id)}"), "Google News", cancellationToken);
            var parameters = ParseParameters(page.Content);
            if (parameters is null)
            {
                return null;
            }

            using var request = new HttpRequestMessage(HttpMethod.Post, $"{origin}/_/DotsSplashUi/data/batchexecute")
            {
                Content = new StringContent(BuildBody(id, parameters.Value.Timestamp, parameters.Value.Signature), Encoding.UTF8, "application/x-www-form-urlencoded"),
            };
            var response = await SourceHttp.SendTextAsync(client, request, "Google News", cancellationToken);
            return ParseResponse(response);
        }
        catch (SourceException exception)
        {
            LogNotResolved(_logger, exception.ErrorCode);
            return null;
        }
    }

    /// <summary>The identifier of a link like <c>https://news.google.com/rss/articles/{id}?oc=5</c>.</summary>
    internal static string? ArticleId(string link)
    {
        if (!Uri.TryCreate(link, UriKind.Absolute, out var uri))
        {
            return null;
        }

        var segments = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        var index = Array.FindIndex(segments, segment => segment.Equals("articles", StringComparison.OrdinalIgnoreCase));
        return index >= 0 && index + 1 < segments.Length ? segments[index + 1] : null;
    }

    /// <summary>The timestamp and signature the article page carries for its identifier.</summary>
    internal static (string Timestamp, string Signature)? ParseParameters(string html)
    {
        var timestamp = Timestamp().Match(html);
        var signature = Signature().Match(html);
        return timestamp.Success && signature.Success
            ? (WebUtility.HtmlDecode(timestamp.Groups[1].Value), WebUtility.HtmlDecode(signature.Groups[1].Value))
            : null;
    }

    internal static string BuildBody(string id, string timestamp, string signature)
    {
        var payload = JsonSerializer.Serialize(new object?[]
        {
            "garturlreq",
            new object?[]
            {
                new object?[] { "X", "X", new[] { "X", "X" }, null, null, 1, 1, "US:en", null, 1, null, null, null, null, null, 0, 1 },
                "X", "X", 1, new[] { 1, 1, 1 }, 1, 1, null, 0, 0, null, 0,
            },
            id,
            long.TryParse(timestamp, out var number) ? number : 0,
            signature,
        });
        var request = JsonSerializer.Serialize(new object[] { new object[] { new object[] { "Fbv4je", payload } } });
        return "f.req=" + Uri.EscapeDataString(request);
    }

    /// <summary>The address in the response of <c>batchexecute</c>: <c>["garturlres","https://…",1]</c>.</summary>
    internal static string? ParseResponse(string response)
    {
        var match = Response().Match(response);
        if (!match.Success)
        {
            return null;
        }

        // The address travels inside a JSON string that is itself inside a JSON string, so it is escaped twice.
        var address = Unescape(Unescape(match.Groups[1].Value));
        return Uri.TryCreate(address, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
            ? uri.AbsoluteUri
            : null;
    }

    private static string Unescape(string text)
    {
        try
        {
            return JsonSerializer.Deserialize<string>("\"" + text + "\"") ?? text;
        }
        catch (JsonException)
        {
            return text;
        }
    }

    [GeneratedRegex("data-n-a-ts=\"([^\"]+)\"")]
    private static partial Regex Timestamp();

    [GeneratedRegex("data-n-a-sg=\"([^\"]+)\"")]
    private static partial Regex Signature();

    [GeneratedRegex(@"garturlres\\"",\\""(https?:[^""\\]*(?:\\[^""][^""\\]*)*)\\""")]
    private static partial Regex Response();

    [LoggerMessage(Level = LogLevel.Debug, Message = "Google News link not resolved: {ErrorCode}")]
    private static partial void LogNotResolved(ILogger logger, string errorCode);
}
