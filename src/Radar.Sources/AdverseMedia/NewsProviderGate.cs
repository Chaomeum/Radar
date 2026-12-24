using System.Globalization;
using System.Net;
using System.Threading.RateLimiting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Radar.Contracts;

namespace Radar.Sources.AdverseMedia;

/// <summary>
/// State shared by every <see cref="NewsThrottlingHandler"/> of the worker: a token bucket and a circuit breaker per news
/// provider host. The bucket holds 5 seconds of requests, so a search starts without waiting while the pace allows it.
/// </summary>
public sealed partial class NewsProviderGate : IDisposable
{
    private readonly Dictionary<string, Provider> _providers = new(StringComparer.OrdinalIgnoreCase);
    private readonly NewsThrottlingOptions _options;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<NewsProviderGate> _logger;

    public NewsProviderGate(IOptions<NewsThrottlingOptions> options, TimeProvider timeProvider, ILogger<NewsProviderGate> logger)
    {
        ArgumentNullException.ThrowIfNull(options);
        _options = options.Value;
        _timeProvider = timeProvider;
        _logger = logger;
        Add(_options.GoogleHost, _options.GoogleRequestsPerMinute);
        Add(_options.BingHost, _options.BingRequestsPerMinute);
    }

    /// <summary>Waits for the turn of the provider of <paramref name="uri"/>; other hosts pass at once.</summary>
    /// <exception cref="SourceException">The circuit is open or no turn came within <see cref="NewsThrottlingOptions.MaxWaitSeconds"/>.</exception>
    public async ValueTask<IDisposable?> EnterAsync(Uri? uri, CancellationToken cancellationToken)
    {
        if (uri is null || !_providers.TryGetValue(uri.Host, out var provider))
        {
            return null;
        }

        ThrowIfOpen(provider);
        if (provider.Limiter is null)
        {
            return null;
        }

        var lease = await AcquireAsync(provider, cancellationToken);
        if (!lease.IsAcquired)
        {
            lease.Dispose();
            throw new SourceException(
                SearchErrorCodes.RateLimited,
                $"No turn to call {provider.Host} within {_options.MaxWaitSeconds.ToString(CultureInfo.InvariantCulture)} s.",
                retryable: true)
            {
                Fault = new SourceFault(SourceFaultKinds.Ours, null, nameof(NewsProviderGate)),
            };
        }

        try
        {
            // The circuit may have opened while the request waited for its turn.
            ThrowIfOpen(provider);
            return lease;
        }
        catch
        {
            lease.Dispose();
            throw;
        }
    }

    /// <summary>Counts the 429 and 503 answers of a provider and opens its circuit after <see cref="NewsThrottlingOptions.BreakAfter"/> in a row.</summary>
    public void Observe(Uri? uri, HttpResponseMessage response)
    {
        ArgumentNullException.ThrowIfNull(response);
        if (uri is null || !_providers.TryGetValue(uri.Host, out var provider))
        {
            return;
        }

        if (response.StatusCode is not (HttpStatusCode.TooManyRequests or HttpStatusCode.ServiceUnavailable))
        {
            lock (provider)
            {
                provider.Failures = 0;
            }

            return;
        }

        var now = _timeProvider.GetUtcNow();
        lock (provider)
        {
            provider.Failures++;
            if (provider.Failures < Math.Max(1, _options.BreakAfter) || provider.OpenUntil > now)
            {
                return;
            }

            var breakFor = TimeSpan.FromSeconds(Math.Max(0, _options.BreakSeconds));
            if (SourceHttp.RetryAfterOf(response) is { } retryAfter && retryAfter > breakFor)
            {
                breakFor = retryAfter;
            }

            provider.OpenUntil = now + breakFor;
            provider.Failures = 0;
            LogOpened(_logger, provider.Host, (int)breakFor.TotalSeconds, (int)response.StatusCode, _options.BreakAfter);
        }
    }

    public void Dispose()
    {
        foreach (var provider in _providers.Values)
        {
            provider.Limiter?.Dispose();
        }
    }

    private void Add(string host, int requestsPerMinute)
    {
        if (string.IsNullOrWhiteSpace(host) || _providers.ContainsKey(host))
        {
            return;
        }

        var limiter = requestsPerMinute <= 0
            ? null
            : new TokenBucketRateLimiter(new TokenBucketRateLimiterOptions
            {
                TokenLimit = Math.Max(1, requestsPerMinute / 12),
                TokensPerPeriod = 1,
                ReplenishmentPeriod = TimeSpan.FromMinutes(1) / requestsPerMinute,
                QueueLimit = int.MaxValue,
                QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                AutoReplenishment = true,
            });
        _providers[host] = new Provider(host, limiter);
    }

    private async ValueTask<RateLimitLease> AcquireAsync(Provider provider, CancellationToken cancellationToken)
    {
        var maxWait = TimeSpan.FromSeconds(Math.Max(0, _options.MaxWaitSeconds));
        if (maxWait == TimeSpan.Zero)
        {
            return provider.Limiter!.AttemptAcquire();
        }

        using var timeout = new CancellationTokenSource(maxWait, _timeProvider);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
        try
        {
            return await provider.Limiter!.AcquireAsync(1, linked.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new FailedLease();
        }
    }

    private void ThrowIfOpen(Provider provider)
    {
        DateTimeOffset openUntil;
        lock (provider)
        {
            openUntil = provider.OpenUntil;
        }

        var remaining = openUntil - _timeProvider.GetUtcNow();
        if (remaining > TimeSpan.Zero)
        {
            throw new SourceException(
                SearchErrorCodes.RateLimited,
                $"Requests to {provider.Host} are paused for {Math.Ceiling(remaining.TotalSeconds).ToString(CultureInfo.InvariantCulture)} s after repeated HTTP 429 or 503 answers.",
                retryable: true)
            {
                RetryAfter = remaining,
                Fault = new SourceFault(SourceFaultKinds.Ours, null, nameof(NewsProviderGate)),
            };
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Paused the requests to {Host} for {Seconds} s after {Failures} answers in a row with HTTP 429 or 503 (last {Status})")]
    private static partial void LogOpened(ILogger logger, string host, int seconds, int status, int failures);

    private sealed class Provider(string host, TokenBucketRateLimiter? limiter)
    {
        public string Host { get; } = host;
        public TokenBucketRateLimiter? Limiter { get; } = limiter;
        public int Failures { get; set; }
        public DateTimeOffset OpenUntil { get; set; }
    }

    private sealed class FailedLease : RateLimitLease
    {
        public override bool IsAcquired => false;
        public override IEnumerable<string> MetadataNames => [];

        public override bool TryGetMetadata(string metadataName, out object? metadata)
        {
            metadata = null;
            return false;
        }
    }
}
