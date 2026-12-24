using System.Diagnostics.CodeAnalysis;
using System.Net;

namespace Radar.Sources.Web;

/// <summary>A page downloaded by <see cref="SafeWebFetcher"/>, or why it could not be.</summary>
public sealed record WebFetchResult
{
    /// <summary>Address after the redirects; for failures, the last one tried.</summary>
    public Uri? FinalUri { get; init; }

    /// <summary>The HTML, decoded with the charset of the response or of its <c>meta</c> tag.</summary>
    public string? Html { get; init; }

    /// <summary>The body in UTF-8, kept as evidence: the bytes as received when the page already was UTF-8.</summary>
    public byte[]? Content { get; init; }

    /// <summary>One of <see cref="WebFetchErrors"/>; null when the page was downloaded.</summary>
    public string? Error { get; init; }

    [MemberNotNullWhen(true, nameof(FinalUri), nameof(Html), nameof(Content))]
    [MemberNotNullWhen(false, nameof(Error))]
    public bool Succeeded => Error is null;

    public static WebFetchResult Success(Uri finalUri, byte[] content, string html) =>
        new() { FinalUri = finalUri, Content = content, Html = html };

    public static WebFetchResult Failure(string error, Uri? lastUri) =>
        new() { Error = error, FinalUri = lastUri };
}
