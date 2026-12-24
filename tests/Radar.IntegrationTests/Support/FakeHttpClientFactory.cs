namespace Radar.IntegrationTests.Support;

/// <summary>An <see cref="IHttpClientFactory"/> whose every client talks to one <see cref="FakeReceiver"/>.</summary>
public sealed class FakeHttpClientFactory(FakeReceiver receiver) : IHttpClientFactory
{
    /// <inheritdoc />
    public HttpClient CreateClient(string name) => new(receiver, disposeHandler: false);
}
