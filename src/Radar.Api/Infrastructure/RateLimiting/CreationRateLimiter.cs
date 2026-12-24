using System.Threading.RateLimiting;
using Microsoft.Extensions.Options;

namespace Radar.Api.Infrastructure.RateLimiting;

/// <summary>
/// A fixed window of one minute per tenant, held in memory, so each API instance counts on its own. A fixed window applies the
/// rule as written (at most N creations a minute), never queues (a rejected request answers at once instead of adding latency)
/// and its lease says when to retry.
/// </summary>
public sealed class CreationRateLimiter : IDisposable
{
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(1);

    private readonly PartitionedRateLimiter<Guid>? _limiter;

    public CreationRateLimiter(IOptions<RateLimitingOptions> options)
    {
        ArgumentNullException.ThrowIfNull(options);
        PermitLimit = Math.Max(1, options.Value.CreationsPerMinute);
        if (options.Value.Enabled)
        {
            _limiter = PartitionedRateLimiter.Create<Guid, Guid>(tenantId => RateLimitPartition.GetFixedWindowLimiter(tenantId, _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = PermitLimit,
                Window = Window,
                QueueLimit = 0,
                AutoReplenishment = false,
            }));
        }
    }

    /// <summary>Whether the limit applies (<see cref="RateLimitingOptions.Enabled"/>).</summary>
    public bool IsEnabled => _limiter is not null;

    /// <summary>Most creations a tenant has in a window.</summary>
    public int PermitLimit { get; }

    /// <summary>Takes <paramref name="creations"/> (at least 1, at most <see cref="PermitLimit"/>) from the window of the tenant.</summary>
    /// <param name="tenantId">The tenant the request acts for.</param>
    /// <param name="creations">How many screenings the request creates.</param>
    /// <param name="retryAfter">When rejected, how long to wait before retrying.</param>
    /// <returns>Whether the request may go on; always true when the limit is off.</returns>
    public bool TryAcquire(Guid tenantId, int creations, out TimeSpan retryAfter)
    {
        retryAfter = TimeSpan.Zero;
        if (_limiter is null)
        {
            return true;
        }

        using var lease = _limiter.AttemptAcquire(tenantId, Math.Clamp(creations, 1, PermitLimit));
        if (lease.IsAcquired)
        {
            return true;
        }

        retryAfter = lease.TryGetMetadata(MetadataName.RetryAfter, out var wait) && wait > TimeSpan.Zero ? wait : Window;
        return false;
    }

    public void Dispose() => _limiter?.Dispose();
}
