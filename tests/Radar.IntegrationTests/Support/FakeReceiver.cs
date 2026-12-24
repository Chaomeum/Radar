using System.Net;
using System.Net.Http.Headers;

namespace Radar.IntegrationTests.Support;

/// <summary>A webhook receiver that answers every request with a fixed status and records what it was sent.</summary>
public sealed class FakeReceiver(HttpStatusCode status, TimeSpan? retryAfter = null) : HttpMessageHandler
{
    /// <summary>The requests received so far, in order.</summary>
    public System.Collections.Concurrent.ConcurrentQueue<ReceivedRequest> Requests { get; } = new();

    /// <summary>How long the receiver takes to answer a request to the given host; none by default.</summary>
    public Func<string, TimeSpan>? DelayFor { get; set; }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Requests.Enqueue(new ReceivedRequest(request.RequestUri!.ToString(), request.Headers));
        if (DelayFor?.Invoke(request.RequestUri.Host) is { } delay && delay > TimeSpan.Zero)
        {
            await Task.Delay(delay, cancellationToken).ConfigureAwait(false);
        }

        var response = new HttpResponseMessage(status);
        if (retryAfter is { } wait)
        {
            response.Headers.RetryAfter = new RetryConditionHeaderValue(wait);
        }

        return response;
    }

    /// <summary>One request seen by the receiver.</summary>
    public sealed record ReceivedRequest(string Uri, HttpRequestHeaders Headers);
}
