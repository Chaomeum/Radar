using System.Net;
using Radar.Contracts;
using Radar.Sources.Web;

namespace Radar.Sources;

/// <summary>HTTP calls of the scrapers, with the failures translated to <see cref="SearchErrorCodes"/>.</summary>
public static class SourceHttp
{
    /// <summary>Name of the <see cref="HttpClient"/> the scrapers use.</summary>
    public const string ClientName = "radar-sources";

    /// <summary>Largest body a source may return; the biggest official lists are a few tens of MB.</summary>
    public const long MaxResponseBytes = 100L * 1024 * 1024;

    /// <summary>Redirects followed before giving up.</summary>
    public const int MaxRedirects = 5;

    /// <summary>The longest <c>Retry-After</c> taken from a source; the processing budget of the worker is far shorter anyway.</summary>
    public static readonly TimeSpan MaxRetryAfter = TimeSpan.FromHours(1);

    /// <summary>A downloaded text and the date the server says it was last modified.</summary>
    /// <param name="Content">The body.</param>
    /// <param name="LastModified">The <c>Last-Modified</c> header, if any.</param>
    public sealed record TextResponse(string Content, DateTimeOffset? LastModified);

    /// <summary>
    /// The handler of <see cref="ClientName"/>: no proxy, and every connection, redirects included, is checked against the
    /// addresses actually connected to, so a source (or a redirect from it) cannot reach private or reserved addresses.
    /// </summary>
    public static SocketsHttpHandler CreateHandler() => new()
    {
        AllowAutoRedirect = true,
        MaxAutomaticRedirections = MaxRedirects,
        UseProxy = false,
        AutomaticDecompression = DecompressionMethods.All,
        ConnectTimeout = TimeSpan.FromSeconds(15),
        PooledConnectionLifetime = TimeSpan.FromMinutes(5),
        ConnectCallback = SafeWebFetcher.ConnectAsync,
    };

    public static async Task<TextResponse> GetTextAsync(HttpClient client, Uri uri, string sourceName, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(uri);

        var headersReceived = false;
        try
        {
            using var response = await client.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            headersReceived = true;
            EnsureSuccess(response, sourceName);
            var content = await ReadTextAsync(response.Content, sourceName, cancellationToken);
            return new TextResponse(content, response.Content.Headers.LastModified);
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            throw Timeout(sourceName, exception, headersReceived);
        }
        catch (HttpRequestException exception)
        {
            throw Unreachable(sourceName, exception);
        }
    }

    public static async Task<(byte[] Content, DateTimeOffset? LastModified)> GetBytesAsync(HttpClient client, Uri uri, string sourceName, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(uri);

        var headersReceived = false;
        try
        {
            using var response = await client.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            headersReceived = true;
            EnsureSuccess(response, sourceName);
            var content = await ReadBytesAsync(response.Content, sourceName, cancellationToken);
            return (content, response.Content.Headers.LastModified);
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            throw Timeout(sourceName, exception, headersReceived);
        }
        catch (HttpRequestException exception)
        {
            throw Unreachable(sourceName, exception);
        }
    }

    /// <summary>Sends any request and returns the body as text.</summary>
    public static async Task<string> SendTextAsync(HttpClient client, HttpRequestMessage request, string sourceName, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(request);

        var headersReceived = false;
        try
        {
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            headersReceived = true;
            EnsureSuccess(response, sourceName);
            return await ReadTextAsync(response.Content, sourceName, cancellationToken);
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            throw Timeout(sourceName, exception, headersReceived);
        }
        catch (HttpRequestException exception)
        {
            throw Unreachable(sourceName, exception);
        }
    }

    /// <summary>Reads the body as text, failing with <see cref="SearchErrorCodes.SourceUnavailable"/> if it exceeds <see cref="MaxResponseBytes"/>.</summary>
    public static async Task<string> ReadTextAsync(HttpContent content, string sourceName, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(content);
        await BufferAsync(content, sourceName, MaxResponseBytes, cancellationToken);
        return await content.ReadAsStringAsync(cancellationToken);
    }

    /// <summary>Reads the body as bytes, failing with <see cref="SearchErrorCodes.SourceUnavailable"/> if it exceeds <see cref="MaxResponseBytes"/>.</summary>
    public static async Task<byte[]> ReadBytesAsync(HttpContent content, string sourceName, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(content);
        await BufferAsync(content, sourceName, MaxResponseBytes, cancellationToken);
        return await content.ReadAsByteArrayAsync(cancellationToken);
    }

    /// <summary>Buffers the body up to <paramref name="maxBytes"/>; a longer one, declared or streamed, fails the search.</summary>
    internal static async Task BufferAsync(HttpContent content, string sourceName, long maxBytes, CancellationToken cancellationToken)
    {
        if (content.Headers.ContentLength is { } declared && declared > maxBytes)
        {
            throw TooLarge(sourceName);
        }

        try
        {
            await content.LoadIntoBufferAsync(maxBytes, cancellationToken);
        }
        catch (HttpRequestException exception) when (exception.InnerException is null)
        {
            throw TooLarge(sourceName);
        }
    }

    /// <summary>The failure for a connection that could not be made; it never carries the text of the network error.</summary>
    public static SourceException Unreachable(string sourceName, Exception inner) =>
        new(SearchErrorCodes.SourceUnavailable, $"Could not connect to {sourceName}.", retryable: true, inner)
        {
            Fault = SourceFaultClassifier.Classify(inner) ?? new SourceFault(SourceFaultKinds.Unknown, null, inner.GetType().Name),
        };

    /// <summary>Throws <see cref="SearchErrorCodes.RateLimited"/> on 429 and <see cref="SearchErrorCodes.SourceUnavailable"/> on other errors.</summary>
    /// <remarks>A 429 or 503 carries the <c>Retry-After</c> of the source in <see cref="SourceException.RetryAfter"/>.</remarks>
    public static void EnsureSuccess(HttpResponseMessage response, string sourceName)
    {
        ArgumentNullException.ThrowIfNull(response);
        if (response.IsSuccessStatusCode)
        {
            return;
        }

        var host = response.RequestMessage?.RequestUri?.Host.ToLowerInvariant();
        if (response.StatusCode == HttpStatusCode.TooManyRequests)
        {
            throw new SourceException(SearchErrorCodes.RateLimited, $"{sourceName} rate limited the requests (HTTP 429).", retryable: true)
            {
                RetryAfter = RetryAfterOf(response),
                HttpStatus = (int)response.StatusCode,
                Host = host,
                Fault = SourceFaultClassifier.FromHttpStatus((int)response.StatusCode),
            };
        }

        throw new SourceException(
            SearchErrorCodes.SourceUnavailable,
            $"{sourceName} responded with HTTP {(int)response.StatusCode}.",
            retryable: (int)response.StatusCode >= 500 || response.StatusCode is HttpStatusCode.RequestTimeout or HttpStatusCode.Forbidden)
        {
            RetryAfter = response.StatusCode == HttpStatusCode.ServiceUnavailable ? RetryAfterOf(response) : null,
            HttpStatus = (int)response.StatusCode,
            Host = host,
            Fault = SourceFaultClassifier.FromHttpStatus((int)response.StatusCode),
        };
    }

    /// <summary>
    /// The <c>Retry-After</c> of a response as a wait, up to <see cref="MaxRetryAfter"/>. A date is read against the
    /// <c>Date</c> of the same response (the clock of the source), or against this clock when the source sends none.
    /// </summary>
    internal static TimeSpan? RetryAfterOf(HttpResponseMessage response)
    {
        return RetryAfterOf(response.Headers.RetryAfter, response.Headers.Date);
    }

    /// <summary>The <c>Retry-After</c> text of a browser response (seconds or an HTTP date), read like <see cref="RetryAfterOf(HttpResponseMessage)"/>.</summary>
    internal static TimeSpan? RetryAfterOf(string? value, DateTimeOffset? responseDate) =>
        System.Net.Http.Headers.RetryConditionHeaderValue.TryParse(value, out var header) ? RetryAfterOf(header, responseDate) : null;

    private static TimeSpan? RetryAfterOf(System.Net.Http.Headers.RetryConditionHeaderValue? header, DateTimeOffset? responseDate)
    {
        var wait = header?.Delta ?? (header?.Date is { } date ? date - (responseDate ?? TimeProvider.System.GetUtcNow()) : null);
        return wait is { } value && value > TimeSpan.Zero ? (value > MaxRetryAfter ? MaxRetryAfter : value) : null;
    }

    /// <summary>A stall while waiting for the headers says nothing about whose fault it is; one while reading the body is the source stalling.</summary>
    private static SourceException Timeout(string sourceName, Exception inner, bool headersReceived) =>
        new(SearchErrorCodes.SourceUnavailable, $"{sourceName} did not respond in time.", retryable: true, inner)
        {
            Fault = headersReceived
                ? new SourceFault(SourceFaultKinds.SourceDown, SourceCallPhases.Response, nameof(TimeoutException))
                : new SourceFault(SourceFaultKinds.Unknown, SourceCallPhases.Request, nameof(TimeoutException)),
        };

    private static SourceException TooLarge(string sourceName) =>
        new(SearchErrorCodes.SourceUnavailable, $"{sourceName} returned a response that is too large.", retryable: false)
        {
            Fault = new SourceFault(SourceFaultKinds.Changed, SourceCallPhases.Response),
        };
}
