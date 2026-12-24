using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using Radar.Contracts;

namespace Radar.Sources.Web;

/// <summary>
/// Downloads arbitrary web pages (the articles of adverse media) safely: only http and https; never to private, loopback,
/// link-local or reserved addresses, checked on every connection against the addresses actually connected to (so also
/// after each redirect and against DNS rebinding); at most <see cref="MaxRedirects"/> redirects, <see cref="MaxBytes"/>
/// bytes and <see cref="Timeout"/>; and only <c>text/html</c>.
/// </summary>
public sealed partial class SafeWebFetcher(IHttpClientFactory httpClientFactory, ILogger<SafeWebFetcher> logger)
{
    public const string HttpClientName = "radar-web";
    public const int MaxBytes = 2 * 1024 * 1024;
    public const int MaxRedirects = 5;

    private const int CharsetSniffBytes = 2048;

    /// <summary>Time for the whole download, redirects included.</summary>
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    /// <summary>The handler of <see cref="HttpClientName"/>: no proxy, no cookies, no automatic redirects, and the address check on connect.</summary>
    public static SocketsHttpHandler CreateHandler() => new()
    {
        AllowAutoRedirect = false,
        UseProxy = false,
        UseCookies = false,
        AutomaticDecompression = DecompressionMethods.All,
        ConnectTimeout = TimeSpan.FromSeconds(5),
        PooledConnectionLifetime = TimeSpan.FromMinutes(2),
        ConnectCallback = ConnectAsync,
    };

    public async Task<WebFetchResult> FetchAsync(Uri uri, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(uri);
        if (!IsWebUri(uri))
        {
            return WebFetchResult.Failure(WebFetchErrors.InvalidUrl, uri);
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(Timeout);
        var client = httpClientFactory.CreateClient(HttpClientName);
        var current = uri;
        try
        {
            for (var redirects = 0; ; redirects++)
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, current)
                {
                    Version = HttpVersion.Version11,
                    VersionPolicy = HttpVersionPolicy.RequestVersionOrLower,
                };
                using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
                if (!IsRedirect(response.StatusCode))
                {
                    return await ReadAsync(response, current, timeout.Token);
                }

                var next = RedirectTarget(current, response.Headers.Location);
                if (next is null)
                {
                    return WebFetchResult.Failure(WebFetchErrors.Http(response.StatusCode), current);
                }

                if (redirects >= MaxRedirects)
                {
                    return WebFetchResult.Failure(WebFetchErrors.TooManyRedirects, current);
                }

                if (!IsWebUri(next))
                {
                    return WebFetchResult.Failure(WebFetchErrors.InvalidUrl, next);
                }

                current = next;
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return WebFetchResult.Failure(WebFetchErrors.Timeout, current);
        }
        catch (HttpRequestException exception) when (exception.InnerException is BlockedAddressException)
        {
            LogBlocked(logger, current.Host);
            return WebFetchResult.Failure(WebFetchErrors.BlockedAddress, current);
        }
        catch (HttpRequestException exception)
        {
            LogConnectionFailed(logger, current.Host, exception.Message);
            return WebFetchResult.Failure(WebFetchErrors.Connection, current);
        }
    }

    internal static bool IsWebUri(Uri uri) =>
        uri.IsAbsoluteUri
        && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
        && !string.IsNullOrEmpty(uri.Host);

    /// <summary>Decodes the body with the BOM, the charset of the header, the one of the <c>meta</c> tag or UTF-8, in that order.</summary>
    internal static (string Text, Encoding Encoding) Decode(byte[] content, string? charset)
    {
        var (encoding, preamble) = content switch
        {
            [0xEF, 0xBB, 0xBF, ..] => (Encoding.UTF8, 3),
            [0xFF, 0xFE, ..] => (Encoding.Unicode, 2),
            [0xFE, 0xFF, ..] => (Encoding.BigEndianUnicode, 2),
            _ => (EncodingFor(charset) ?? EncodingFor(SniffCharset(content)) ?? Encoding.UTF8, 0),
        };

        return (encoding.GetString(content, preamble, content.Length - preamble), encoding);
    }

    private static Uri? RedirectTarget(Uri current, Uri? location)
    {
        var text = location?.OriginalString.Trim();
        return !string.IsNullOrEmpty(text) && Uri.TryCreate(current, text, out var next) ? next : null;
    }

    private static bool IsRedirect(HttpStatusCode status) => status is
        HttpStatusCode.MovedPermanently or HttpStatusCode.Found or HttpStatusCode.SeeOther
        or HttpStatusCode.TemporaryRedirect or HttpStatusCode.PermanentRedirect;

    private static async Task<WebFetchResult> ReadAsync(HttpResponseMessage response, Uri uri, CancellationToken cancellationToken)
    {
        if (!response.IsSuccessStatusCode)
        {
            return WebFetchResult.Failure(WebFetchErrors.Http(response.StatusCode), uri);
        }

        var contentType = response.Content.Headers.ContentType;
        if (!string.Equals(contentType?.MediaType, "text/html", StringComparison.OrdinalIgnoreCase))
        {
            return WebFetchResult.Failure(WebFetchErrors.NotHtml, uri);
        }

        if (response.Content.Headers.ContentLength > MaxBytes)
        {
            return WebFetchResult.Failure(WebFetchErrors.TooLarge, uri);
        }

        var content = await ReadLimitedAsync(response.Content, cancellationToken);
        if (content is null)
        {
            return WebFetchResult.Failure(WebFetchErrors.TooLarge, uri);
        }

        var (html, encoding) = Decode(content, contentType?.CharSet);
        var utf8 = encoding.CodePage == Encoding.UTF8.CodePage ? content : Encoding.UTF8.GetBytes(html);
        return WebFetchResult.Success(uri, utf8, html);
    }

    private static async Task<byte[]?> ReadLimitedAsync(HttpContent content, CancellationToken cancellationToken)
    {
        var stream = await content.ReadAsStreamAsync(cancellationToken);
        await using (stream)
        {
            using var buffer = new MemoryStream();
            var chunk = new byte[16 * 1024];
            int read;
            while ((read = await stream.ReadAsync(chunk, cancellationToken)) > 0)
            {
                if (buffer.Length + read > MaxBytes)
                {
                    return null;
                }

                buffer.Write(chunk, 0, read);
            }

            return buffer.ToArray();
        }
    }

    private static string? SniffCharset(byte[] content)
    {
        var head = Encoding.Latin1.GetString(content, 0, Math.Min(content.Length, CharsetSniffBytes));
        var match = MetaCharset().Match(head);
        return match.Success ? match.Groups["charset"].Value : null;
    }

    private static Encoding? EncodingFor(string? charset)
    {
        var name = charset?.Trim().Trim('"', '\'');
        if (string.IsNullOrEmpty(name))
        {
            return null;
        }

        // As browsers do (WHATWG Encoding), the latin1 and ASCII labels mean windows-1252.
        if (name.Equals("iso-8859-1", StringComparison.OrdinalIgnoreCase)
            || name.Equals("latin1", StringComparison.OrdinalIgnoreCase)
            || name.Equals("us-ascii", StringComparison.OrdinalIgnoreCase)
            || name.Equals("ascii", StringComparison.OrdinalIgnoreCase))
        {
            name = "windows-1252";
        }

        try
        {
            return Encoding.GetEncoding(name);
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException)
        {
            return CodePagesEncodingProvider.Instance.GetEncoding(name);
        }
    }

    internal static async ValueTask<Stream> ConnectAsync(SocketsHttpConnectionContext context, CancellationToken cancellationToken)
    {
        var host = context.DnsEndPoint.Host.Trim('[', ']');
        IPAddress[] addresses = IPAddress.TryParse(host, out var literal)
            ? [literal]
            : await Dns.GetHostAddressesAsync(host, cancellationToken);
        if (addresses.Length == 0 || !Array.TrueForAll(addresses, PublicAddressPolicy.IsPublic))
        {
            throw new BlockedAddressException(host);
        }

        var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        try
        {
            await socket.ConnectAsync(addresses, context.DnsEndPoint.Port, cancellationToken);
            return new NetworkStream(socket, ownsSocket: true);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    [GeneratedRegex(@"<meta\b[^>]*?charset\s*=\s*[""']?\s*(?<charset>[\w\-:.]+)", RegexOptions.IgnoreCase)]
    private static partial Regex MetaCharset();

    [LoggerMessage(Level = LogLevel.Warning, Message = "Blocked a download from {Host}: it does not resolve only to public addresses")]
    private static partial void LogBlocked(ILogger logger, string host);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Could not download from {Host}: {Reason}")]
    private static partial void LogConnectionFailed(ILogger logger, string host, string reason);

    internal sealed class BlockedAddressException(string host) : Exception($"{host} does not resolve only to public addresses.");
}
