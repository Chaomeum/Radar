using Microsoft.Extensions.Logging.Abstractions;
using Radar.Contracts;
using Radar.Sources;
using Radar.Sources.Sanctions;
using Radar.UnitTests.Support;

namespace Radar.UnitTests.Sanctions;

public sealed class CachedValueTests
{
    private static readonly TimeSpan TimeToLive = TimeSpan.FromHours(6);

    [Fact]
    public async Task a_failed_first_download_fails_the_next_searches_fast_without_downloading_again()
    {
        var clock = new ManualTimeProvider(new DateTimeOffset(2026, 12, 10, 15, 0, 0, TimeSpan.Zero));
        using var cache = new CachedValue<string>("FR", clock, NullLogger.Instance);
        var downloads = 0;
        Task<string> Unreachable(CancellationToken _)
        {
            downloads++;
            throw new HttpRequestException("timed out");
        }

        var first = await Assert.ThrowsAsync<SourceException>(() => cache.GetAsync("a", TimeToLive, Unreachable, CancellationToken.None));
        clock.Advance(TimeSpan.FromMinutes(1));
        var second = await Assert.ThrowsAsync<SourceException>(() => cache.GetAsync("a", TimeToLive, Unreachable, CancellationToken.None));

        Assert.Equal(1, downloads);
        Assert.Equal(SearchErrorCodes.SourceUnavailable, first.ErrorCode);
        Assert.Equal(SearchErrorCodes.SourceUnavailable, second.ErrorCode);
        Assert.True(second.Retryable);
        Assert.Equal(TimeSpan.FromMinutes(4), second.RetryAfter);
    }

    [Fact]
    public async Task the_download_is_tried_again_once_the_wait_after_a_failure_is_over()
    {
        var clock = new ManualTimeProvider(new DateTimeOffset(2026, 12, 10, 15, 0, 0, TimeSpan.Zero));
        using var cache = new CachedValue<string>("FR", clock, NullLogger.Instance);
        var downloads = 0;
        Task<string> FailsOnce(CancellationToken _)
        {
            downloads++;
            return downloads == 1 ? throw new HttpRequestException("timed out") : Task.FromResult("list");
        }

        await Assert.ThrowsAsync<SourceException>(() => cache.GetAsync("a", TimeToLive, FailsOnce, CancellationToken.None));
        clock.Advance(TimeSpan.FromMinutes(5));
        var list = await cache.GetAsync("a", TimeToLive, FailsOnce, CancellationToken.None);

        Assert.Equal("list", list);
        Assert.Equal(2, downloads);
    }

    [Fact]
    public async Task a_new_key_loads_again_before_the_time_to_live_ends_and_the_same_key_does_not()
    {
        var clock = new ManualTimeProvider(new DateTimeOffset(2026, 12, 10, 15, 0, 0, TimeSpan.Zero));
        using var cache = new CachedValue<string>("FR", clock, NullLogger.Instance);
        var loads = new List<string>();
        Func<string, Func<CancellationToken, Task<string>>> from = address => _ =>
        {
            loads.Add(address);
            return Task.FromResult(address);
        };

        await cache.GetAsync("old", TimeToLive, from("old"), CancellationToken.None);
        clock.Advance(TimeSpan.FromMinutes(1));
        await cache.GetAsync("old", TimeToLive, from("old"), CancellationToken.None);
        var changed = await cache.GetAsync("new", TimeToLive, from("new"), CancellationToken.None);

        Assert.Equal("new", changed);
        Assert.Equal(["old", "new"], loads);
    }

    [Fact]
    public async Task the_last_good_copy_of_the_old_key_is_not_served_for_the_new_one()
    {
        var clock = new ManualTimeProvider(new DateTimeOffset(2026, 12, 10, 15, 0, 0, TimeSpan.Zero));
        using var cache = new CachedValue<string>("FR", clock, NullLogger.Instance);
        await cache.GetAsync("old", TimeToLive, _ => Task.FromResult("old list"), CancellationToken.None);
        clock.Advance(TimeSpan.FromMinutes(1));

        var failure = await Assert.ThrowsAsync<SourceException>(() =>
            cache.GetAsync("new", TimeToLive, _ => throw new HttpRequestException("timed out"), CancellationToken.None));

        Assert.Equal(SearchErrorCodes.SourceUnavailable, failure.ErrorCode);
    }

    [Fact]
    public async Task a_failed_download_of_the_new_key_fails_fast_for_that_key_only()
    {
        var clock = new ManualTimeProvider(new DateTimeOffset(2026, 12, 10, 15, 0, 0, TimeSpan.Zero));
        using var cache = new CachedValue<string>("FR", clock, NullLogger.Instance);
        await cache.GetAsync("old", TimeToLive, _ => Task.FromResult("old list"), CancellationToken.None);
        var downloads = 0;
        Task<string> Unreachable(CancellationToken _)
        {
            downloads++;
            throw new HttpRequestException("timed out");
        }

        await Assert.ThrowsAsync<SourceException>(() => cache.GetAsync("new", TimeToLive, Unreachable, CancellationToken.None));
        var second = await Assert.ThrowsAsync<SourceException>(() => cache.GetAsync("new", TimeToLive, Unreachable, CancellationToken.None));
        var reverted = await cache.GetAsync("old", TimeToLive, _ => throw new InvalidOperationException("the old copy is still fresh"), CancellationToken.None);

        Assert.Equal(1, downloads);
        Assert.True(second.Retryable);
        Assert.Equal("old list", reverted);
    }
}
