using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Azure.Core;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Radar.Sources.Classification;

namespace Radar.UnitTests.Support;

/// <summary>A <see cref="FoundryRiskClassifier"/> on a fake deployment, a fake credential and a manual clock.</summary>
internal sealed class FoundryHarness : IDisposable
{
    public const string Endpoint = "https://account.cognitiveservices.azure.com/";

    public FoundryHarness(Func<HttpRequestMessage, HttpResponseMessage> respond, Action<FoundryClassifierOptions>? configure = null)
    {
        var options = new FoundryClassifierOptions { Endpoint = Endpoint };
        configure?.Invoke(options);

        Handler = new FakeHttpHandler(respond);
        Factory = new FakeHttpClientFactory(Handler);
        Credential = new FakeTokenCredential(Clock);
        Classifier = new FoundryRiskClassifier(Factory, Credential, Options.Create(options), Clock, NullLogger<FoundryRiskClassifier>.Instance);
    }

    public ManualTimeProvider Clock { get; } = new(new DateTimeOffset(2026, 11, 30, 15, 0, 0, TimeSpan.Zero));

    public FakeHttpHandler Handler { get; }

    public FakeHttpClientFactory Factory { get; }

    public FakeTokenCredential Credential { get; }

    public FoundryRiskClassifier Classifier { get; }

    /// <summary>A completed answer of the Responses API whose output text is <paramref name="text"/>.</summary>
    public static string CompletedBody(string text) => new JsonObject
    {
        ["status"] = "completed",
        ["output"] = new JsonArray(
            new JsonObject { ["type"] = "reasoning", ["summary"] = new JsonArray() },
            new JsonObject
            {
                ["type"] = "message",
                ["role"] = "assistant",
                ["content"] = new JsonArray(new JsonObject { ["type"] = "output_text", ["text"] = text }),
            }),
    }.ToJsonString();

    public static HttpResponseMessage Completed(string text) => Json(HttpStatusCode.OK, CompletedBody(text));

    public static HttpResponseMessage Json(HttpStatusCode status, string body) => new(status)
    {
        Content = new StringContent(body, Encoding.UTF8, "application/json"),
    };

    public void Dispose()
    {
        Classifier.Dispose();
        Handler.Dispose();
    }
}

/// <summary>Answers every request with <c>respond</c> and remembers the last one.</summary>
internal sealed class FakeHttpHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
{
    public int Calls { get; private set; }

    public HttpMethod? LastMethod { get; private set; }

    public Uri? LastUri { get; private set; }

    public string? LastAuthorization { get; private set; }

    public string? LastBody { get; private set; }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Calls++;
        LastMethod = request.Method;
        LastUri = request.RequestUri;
        LastAuthorization = request.Headers.Authorization?.ToString();
        LastBody = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
        return respond(request);
    }
}

internal sealed class FakeHttpClientFactory(HttpMessageHandler handler) : IHttpClientFactory
{
    public string? LastName { get; private set; }

    public HttpClient CreateClient(string name)
    {
        LastName = name;
        return new HttpClient(handler, disposeHandler: false);
    }
}

/// <summary>Gives tokens that expire one hour after they are asked for, or throws <see cref="Failure"/>.</summary>
internal sealed class FakeTokenCredential(TimeProvider clock) : TokenCredential
{
    public int Calls { get; private set; }

    public IReadOnlyList<string>? LastScopes { get; private set; }

    public Exception? Failure { get; set; }

    public override AccessToken GetToken(TokenRequestContext requestContext, CancellationToken cancellationToken) => Next(requestContext);

    public override ValueTask<AccessToken> GetTokenAsync(TokenRequestContext requestContext, CancellationToken cancellationToken) =>
        ValueTask.FromResult(Next(requestContext));

    private AccessToken Next(TokenRequestContext requestContext)
    {
        Calls++;
        LastScopes = requestContext.Scopes;
        if (Failure is not null)
        {
            throw Failure;
        }

        return new AccessToken($"token-{Calls}", clock.GetUtcNow().AddHours(1));
    }
}
