using System.Net;
using System.Net.Http.Headers;
using Radar.Contracts;
using Radar.Sources;

namespace Radar.UnitTests.Sources;

public sealed class SourceHttpTests
{
    [Fact]
    public async Task a_source_cannot_reach_a_loopback_address_and_the_error_carries_no_network_text()
    {
        using var client = new HttpClient(SourceHttp.CreateHandler());

        var failure = await Assert.ThrowsAsync<SourceException>(() =>
            SourceHttp.GetTextAsync(client, new Uri("http://127.0.0.1:9/lista"), "Prueba", CancellationToken.None));

        Assert.Equal(SearchErrorCodes.SourceUnavailable, failure.ErrorCode);
        Assert.Equal("Could not connect to Prueba.", failure.Message);
    }

    [Fact]
    public async Task a_declared_size_over_the_limit_is_refused()
    {
        using var content = new ByteArrayContent([1, 2, 3]);
        content.Headers.ContentLength = 11;

        var failure = await Assert.ThrowsAsync<SourceException>(() => SourceHttp.BufferAsync(content, "Prueba", 10, CancellationToken.None));

        Assert.Equal(SearchErrorCodes.SourceUnavailable, failure.ErrorCode);
        Assert.False(failure.Retryable);
    }

    [Fact]
    public async Task a_streamed_body_over_the_limit_is_refused()
    {
        using var content = new StreamContent(new MemoryStream(new byte[64]));

        await Assert.ThrowsAsync<SourceException>(() => SourceHttp.BufferAsync(content, "Prueba", 10, CancellationToken.None));
    }

    [Fact]
    public void the_http_status_text_of_the_remote_is_not_repeated()
    {
        using var response = new HttpResponseMessage(HttpStatusCode.BadGateway) { ReasonPhrase = "texto-remoto" };

        var failure = Assert.Throws<SourceException>(() => SourceHttp.EnsureSuccess(response, "Prueba"));

        Assert.DoesNotContain("texto-remoto", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void a_rate_limit_carries_the_wait_the_source_asked_for_in_seconds()
    {
        using var response = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
        response.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(30));

        var failure = Assert.Throws<SourceException>(() => SourceHttp.EnsureSuccess(response, "Prueba"));

        Assert.Equal(SearchErrorCodes.RateLimited, failure.ErrorCode);
        Assert.Equal(TimeSpan.FromSeconds(30), failure.RetryAfter);
    }

    [Fact]
    public void an_unavailable_source_carries_a_retry_after_date_as_a_wait_from_its_own_clock()
    {
        var serverNow = new DateTimeOffset(2026, 12, 7, 12, 0, 0, TimeSpan.Zero);
        using var response = new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
        response.Headers.Date = serverNow;
        response.Headers.RetryAfter = new RetryConditionHeaderValue(serverNow.AddMinutes(2));

        var failure = Assert.Throws<SourceException>(() => SourceHttp.EnsureSuccess(response, "Prueba"));

        Assert.Equal(SearchErrorCodes.SourceUnavailable, failure.ErrorCode);
        Assert.Equal(TimeSpan.FromMinutes(2), failure.RetryAfter);
    }

    [Fact]
    public void an_absurd_retry_after_is_capped_and_a_missing_one_is_none()
    {
        using var absurd = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
        absurd.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromDays(30));
        using var none = new HttpResponseMessage(HttpStatusCode.TooManyRequests);

        Assert.Equal(SourceHttp.MaxRetryAfter, Assert.Throws<SourceException>(() => SourceHttp.EnsureSuccess(absurd, "Prueba")).RetryAfter);
        Assert.Null(Assert.Throws<SourceException>(() => SourceHttp.EnsureSuccess(none, "Prueba")).RetryAfter);
    }
}
