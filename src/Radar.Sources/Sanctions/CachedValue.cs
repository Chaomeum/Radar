using Microsoft.Extensions.Logging;
using Radar.Contracts;

namespace Radar.Sources.Sanctions;

/// <summary>
/// Keeps a downloaded list in memory. Only one download runs at a time; if a refresh fails the previous copy is used
/// and, with no copy at all, the search fails as <see cref="SearchErrorCodes.SourceUnavailable"/> so it can be retried.
/// After a failed first download, searches fail fast for a while instead of each one waiting for the same timeout.
/// The copy belongs to a key (the address and the settings it was loaded with): a search with another key never gets it, so a changed address takes effect on the next search.
/// </summary>
public sealed class CachedValue<T>(string name, TimeProvider timeProvider, ILogger logger) : IDisposable
    where T : class
{
    private static readonly TimeSpan RetryAfterFailure = TimeSpan.FromMinutes(5);

    private readonly SemaphoreSlim _gate = new(1, 1);
    private volatile Snapshot? _current;
    private volatile Failure? _failure;

    public async Task<T> GetAsync(string key, TimeSpan timeToLive, Func<CancellationToken, Task<T>> load, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(load);

        if (IsFresh(_current, key, timeToLive) is { } fresh)
        {
            return fresh;
        }

        ThrowIfFailedRecently(key);
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var snapshot = _current;
            if (IsFresh(snapshot, key, timeToLive) is { } loaded)
            {
                return loaded;
            }

            ThrowIfFailedRecently(key);
            try
            {
                var value = await load(cancellationToken);
                _current = new Snapshot(key, value, timeProvider.GetUtcNow(), null);
                _failure = null;
                return value;
            }
            catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                if (snapshot is null || snapshot.Key != key)
                {
                    var error = exception as SourceException ?? SourceHttp.Unreachable(name, exception);
                    _failure = new Failure(key, error, timeProvider.GetUtcNow() + RetryAfterFailure);
                    throw error;
                }

                logger.LogWarning(exception, "Could not refresh {List}; using the copy loaded at {LoadedAt}", name, snapshot.LoadedAt);
                _current = snapshot with { RetryAfter = timeProvider.GetUtcNow() + RetryAfterFailure };
                return snapshot.Value;
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Dispose() => _gate.Dispose();

    private void ThrowIfFailedRecently(string key)
    {
        if (_current?.Key != key && _failure is { } failure && failure.Key == key && timeProvider.GetUtcNow() is var now && now < failure.RetryAt)
        {
            throw new SourceException(failure.Error.ErrorCode, failure.Error.Message, retryable: true, failure.Error)
            {
                RetryAfter = failure.RetryAt - now,
            };
        }
    }

    private T? IsFresh(Snapshot? snapshot, string key, TimeSpan timeToLive)
    {
        if (snapshot is null || snapshot.Key != key)
        {
            return null;
        }

        var now = timeProvider.GetUtcNow();
        return now - snapshot.LoadedAt < timeToLive || (snapshot.RetryAfter is { } retryAfter && now < retryAfter) ? snapshot.Value : null;
    }

    private sealed record Snapshot(string Key, T Value, DateTimeOffset LoadedAt, DateTimeOffset? RetryAfter);

    private sealed record Failure(string Key, SourceException Error, DateTimeOffset RetryAt);
}
