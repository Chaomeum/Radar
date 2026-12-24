namespace Radar.Sources.AdverseMedia;

/// <summary>
/// Paces the requests to the news providers and stops calling a provider that keeps answering 429 or 503, with the
/// shared state of <see cref="NewsProviderGate"/>. A rejected request fails with <see cref="SourceException"/>
/// (<c>RateLimited</c>) without reaching the provider.
/// </summary>
public sealed class NewsThrottlingHandler(NewsProviderGate gate) : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        using var turn = await gate.EnterAsync(request.RequestUri, cancellationToken);
        var response = await base.SendAsync(request, cancellationToken);
        gate.Observe(request.RequestUri, response);
        return response;
    }
}
