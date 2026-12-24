using System.Net.Http.Headers;
using Radar.Api.Notifications;

namespace Radar.UnitTests.Notifications;

/// <summary>Covers when a failed webhook is retried and how long it waits.</summary>
public sealed class WebhookRetryPolicyTests
{
    [Fact]
    public void only_gone_is_permanent()
    {
        Assert.True(WebhookRetryPolicy.IsPermanent(410));
        Assert.False(WebhookRetryPolicy.IsPermanent(500));
        Assert.False(WebhookRetryPolicy.IsPermanent(429));
    }

    [Fact]
    public void the_jitter_stays_within_twenty_percent_of_the_backoff()
    {
        var backoff = WebhookSigner.BackoffAfter(2);

        var low = WebhookRetryPolicy.NextDelay(2, null, 0);
        var high = WebhookRetryPolicy.NextDelay(2, null, 0.999999);

        Assert.InRange(low.TotalSeconds, backoff.TotalSeconds * 0.8 - 0.01, backoff.TotalSeconds * 0.8 + 0.01);
        Assert.InRange(high.TotalSeconds, backoff.TotalSeconds * 1.19, backoff.TotalSeconds * 1.2 + 0.01);
    }

    [Fact]
    public void a_longer_retry_after_wins_but_never_beyond_an_hour()
    {
        Assert.Equal(TimeSpan.FromMinutes(30), WebhookRetryPolicy.NextDelay(1, TimeSpan.FromMinutes(30), 0.5));
        Assert.Equal(WebhookRetryPolicy.MaxDelay, WebhookRetryPolicy.NextDelay(1, TimeSpan.FromHours(5), 0.5));
    }

    [Fact]
    public void retry_after_is_read_as_seconds_or_as_a_date()
    {
        var now = DateTimeOffset.Parse("2026-01-01T00:00:00Z");

        Assert.Equal(TimeSpan.FromSeconds(90), WebhookRetryPolicy.ParseRetryAfter(new RetryConditionHeaderValue(TimeSpan.FromSeconds(90)), now));
        Assert.Equal(TimeSpan.FromMinutes(2), WebhookRetryPolicy.ParseRetryAfter(new RetryConditionHeaderValue(now.AddMinutes(2)), now));
        Assert.Null(WebhookRetryPolicy.ParseRetryAfter(new RetryConditionHeaderValue(now.AddMinutes(-2)), now));
        Assert.Null(WebhookRetryPolicy.ParseRetryAfter(null, now));
    }
}
