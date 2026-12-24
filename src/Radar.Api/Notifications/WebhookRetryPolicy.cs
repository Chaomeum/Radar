using System.Net;
using System.Net.Http.Headers;

namespace Radar.Api.Notifications;

/// <summary>
/// What to do with a webhook that the receiver did not accept: whether another attempt is worth making and when. The
/// receiver can say so itself (<c>410 Gone</c> means stop; <c>Retry-After</c> means wait at least that long), and the wait
/// has jitter so many deliveries that failed together do not come back together.
/// </summary>
public static class WebhookRetryPolicy
{
    /// <summary>The fraction of the backoff that the jitter adds or removes (0.2 is ±20 %).</summary>
    public const double JitterFraction = 0.2;

    /// <summary>The longest a delivery waits for its next attempt, even when the receiver asks for more.</summary>
    public static readonly TimeSpan MaxDelay = TimeSpan.FromHours(1);

    /// <summary>Whether the status says the receiver will never accept the delivery (the endpoint is gone).</summary>
    public static bool IsPermanent(int statusCode) => statusCode == (int)HttpStatusCode.Gone;

    /// <summary>The wait before the next attempt.</summary>
    /// <param name="attempts">Attempts made so far, including the one that just failed.</param>
    /// <param name="retryAfter">What the receiver asked for, when it did.</param>
    /// <param name="jitterSample">A value in [0, 1) that picks where the jitter falls; random in production.</param>
    public static TimeSpan NextDelay(int attempts, TimeSpan? retryAfter, double jitterSample)
    {
        var backoff = WebhookSigner.BackoffAfter(attempts);
        var factor = 1 + (((Math.Clamp(jitterSample, 0, 1) * 2) - 1) * JitterFraction);
        var delay = TimeSpan.FromTicks((long)(backoff.Ticks * factor));
        if (retryAfter is { } asked && asked > delay)
        {
            delay = asked;
        }

        return delay > MaxDelay ? MaxDelay : delay;
    }

    /// <summary>Reads <c>Retry-After</c> (seconds or a date) as a wait from <paramref name="now"/>.</summary>
    public static TimeSpan? ParseRetryAfter(RetryConditionHeaderValue? header, DateTimeOffset now)
    {
        if (header is null)
        {
            return null;
        }

        var wait = header.Delta ?? (header.Date is { } date ? date - now : null);
        return wait is { } value && value > TimeSpan.Zero ? value : null;
    }
}
