using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Radar.Contracts;
using Radar.Execution.Evidences;
using Radar.Sources;

namespace Radar.Execution;

/// <summary>
/// Runs one search: the scraper of the source, with its timeout, its concurrency limit and the retries worth making,
/// and then the upload of its evidences. A problem of the source is never thrown; it comes back as a failed outcome.
/// Only a shutdown is thrown (<see cref="OperationCanceledException"/>), so the message is read again later.
/// </summary>
public sealed partial class SearchExecutor(
    SourceScraperRegistry registry,
    IEvidenceStore evidenceStore,
    IOptions<WorkerOptions> options,
    IOptions<DiagnosticsOptions> diagnostics,
    TimeProvider timeProvider,
    ILogger<SearchExecutor> logger) : IDisposable
{
    // One limit per source. A request that carries another maxConcurrency than the limit in use replaces it, so a catalog
    // change applies to the next search without restarting; searches already running finish on the limit they took.
    private readonly ConcurrentDictionary<string, SourceLimit> _limits = new(StringComparer.OrdinalIgnoreCase);

    public async Task<SearchOutcome> ExecuteAsync(SearchRequestedMessage request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var start = timeProvider.GetTimestamp();
        var code = request.Source.Code;
        if (!registry.TryGet(code, out var scraper))
        {
            return Failed(request, new AttemptError(SearchErrorCodes.UnsupportedSource, $"This worker does not have the source {code}.", Retryable: false), attempts: 0, start);
        }

        if (request.ExpiresAt is { } expiresAt && expiresAt <= timeProvider.GetUtcNow())
        {
            LogExpired(logger, code, request.SearchId, expiresAt);
            return Failed(request, new AttemptError(SearchErrorCodes.Expired, "The search reached the worker after its deadline and was not run.", Retryable: false), attempts: 0, start);
        }

        var settings = options.Value;
        var maxAttempts = Math.Clamp(settings.MaxAttempts, 1, 10);
        var budget = TimeSpan.FromSeconds(Math.Max(1, settings.MaxProcessingSeconds));
        var timeout = TimeSpan.FromSeconds(Math.Max(1, request.Source.TimeoutSeconds));
        var limit = LimitFor(code, Math.Max(1, request.Source.MaxConcurrency));
        var query = SourceQuery.From(request);
        var calls = diagnostics.Value.CaptureCalls ? new List<SourceCallEvent>() : null;
        LogStarting(logger, code, request.SearchId);

        for (var attempt = 1; ; attempt++)
        {
            var (result, error, attemptMs) = await TryScrapeAsync(scraper, query, limit, timeout, cancellationToken);
            if (result is not null)
            {
                calls?.Add(CallOf(attempt, error: null, attemptMs, backoff: null));
                var completed = await CompleteAsync(request, result, attempt, start, calls, cancellationToken);
                LogReuse(request, query);
                return completed;
            }

            cancellationToken.ThrowIfCancellationRequested();
            var backoff = TimeSpan.FromSeconds(Math.Max(0, settings.RetryDelaySeconds) * attempt);
            var delay = RetryDelay(backoff, error!.RetryAfter, Random.Shared.NextDouble());
            var elapsed = timeProvider.GetElapsedTime(start);
            var giveUp = !error.Retryable || attempt >= maxAttempts || elapsed + delay + timeout > budget;
            calls?.Add(CallOf(attempt, error, attemptMs, giveUp ? null : delay));
            if (giveUp)
            {
                LogFailed(logger, code, request.SearchId, error.Code, attempt, error.Message);
                LogReuse(request, query);
                return Failed(request, error, attempt, start, calls);
            }

            LogRetrying(logger, code, request.SearchId, error.Code, attempt, delay.TotalSeconds);
            await Task.Delay(delay, timeProvider, cancellationToken);
        }
    }

    public void Dispose()
    {
        // Replaced limits are not disposed (a search may still hold one); an unreferenced SemaphoreSlim needs no finalizer work.
        foreach (var limit in _limits.Values)
        {
            limit.Semaphore.Dispose();
        }
    }

    /// <summary>
    /// The wait before the next attempt: never less than what the source asked for (<paramref name="retryAfter"/>) nor half
    /// of <paramref name="backoff"/>, plus up to another half of it at random, so searches that failed together against the
    /// same source (a rate limit, an outage) do not all come back at the same instant.
    /// </summary>
    /// <param name="backoff">The base wait for this attempt.</param>
    /// <param name="retryAfter">The <c>Retry-After</c> of the source, when it sent one.</param>
    /// <param name="jitterSample">A value in [0, 1) that picks where the jitter falls; random in production.</param>
    internal static TimeSpan RetryDelay(TimeSpan backoff, TimeSpan? retryAfter, double jitterSample)
    {
        var half = backoff / 2;
        var floor = retryAfter is { } asked && asked > half ? asked : half;
        return floor + (half * Math.Clamp(jitterSample, 0, 1));
    }

    private SemaphoreSlim LimitFor(string code, int maxConcurrency) =>
        _limits.AddOrUpdate(
            code,
            _ => new SourceLimit(maxConcurrency, new SemaphoreSlim(maxConcurrency)),
            (_, current) => current.Max == maxConcurrency ? current : new SourceLimit(maxConcurrency, new SemaphoreSlim(maxConcurrency))).Semaphore;

    private async Task<(SourceScrapeResult? Result, AttemptError? Error, int DurationMs)> TryScrapeAsync(
        ISourceScraper scraper, SourceQuery query, SemaphoreSlim limit, TimeSpan timeout, CancellationToken cancellationToken)
    {
        await limit.WaitAsync(cancellationToken);
        var started = timeProvider.GetTimestamp();
        try
        {
            using var timer = new CancellationTokenSource(timeout, timeProvider);
            using var attempt = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timer.Token);
            try
            {
                return (await scraper.SearchAsync(query, attempt.Token), null, ElapsedMs(started));
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                return (null, new AttemptError(SearchErrorCodes.Timeout, $"The source did not answer within {timeout.TotalSeconds:0} seconds.", Retryable: true, Fault: new SourceFault(SourceFaultKinds.Unknown, SourceCallPhases.Request, nameof(TimeoutException))), ElapsedMs(started));
            }
            catch (SourceException exception)
            {
                return (null, new AttemptError(exception.ErrorCode, exception.Message, exception.Retryable, exception.RetryAfter, exception.HttpStatus, exception.Host, FaultOf(exception)), ElapsedMs(started));
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                LogUnexpected(logger, exception, query.Source.Code, query.SearchId);
                return (null, new AttemptError(SearchErrorCodes.WorkerError, $"Unexpected error while querying the source: {exception.Message}", Retryable: false, Fault: SourceFaultClassifier.Classify(exception) ?? new SourceFault(SourceFaultKinds.Ours, null, exception.GetType().Name)), ElapsedMs(started));
            }
        }
        finally
        {
            limit.Release();
        }
    }

    private async Task<SearchOutcome> CompleteAsync(
        SearchRequestedMessage request, SourceScrapeResult result, int attempts, long start, List<SourceCallEvent>? calls, CancellationToken cancellationToken)
    {
        var evidences = new List<EvidenceMessage>(result.Evidences.Count);
        var capturedAt = timeProvider.GetUtcNow();
        try
        {
            for (var i = 0; i < result.Evidences.Count; i++)
            {
                var location = new EvidenceLocation(request.TenantCode, request.ResultId, i + 1, capturedAt);
                evidences.Add(await evidenceStore.SaveAsync(location, result.Evidences[i], cancellationToken));
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            LogEvidenceNotSaved(logger, exception, request.Source.Code, request.SearchId);
            var error = new AttemptError(
                SearchErrorCodes.WorkerError,
                $"The search finished but its evidence could not be saved: {exception.Message}",
                Retryable: true,
                Fault: new SourceFault(SourceFaultKinds.Ours, null, exception.GetType().Name));
            return Failed(request, error, attempts, start, calls);
        }

        var durationMs = ElapsedMs(start);
        LogCompleted(logger, request.Source.Code, request.SearchId, result.MatchCount, attempts, durationMs);
        return SearchOutcome.Of(new SearchCompletedMessage
        {
            MessageId = Guid.CreateVersion7(timeProvider.GetUtcNow()),
            SearchId = request.SearchId,
            ResultId = request.ResultId,
            SourceCode = request.Source.Code,
            HasMatches = result.HasMatches,
            MatchCount = result.MatchCount,
            Summary = result.Summary,
            PayloadSchemaVersion = result.PayloadSchemaVersion,
            Payload = result.Payload,
            Findings = result.Findings,
            Evidences = evidences,
            IsPartial = result.IsPartial,
            Calls = Capped(calls),
            DurationMs = durationMs,
            Attempts = attempts,
            CompletedAt = timeProvider.GetUtcNow(),
        });
    }

    private SearchOutcome Failed(SearchRequestedMessage request, AttemptError error, int attempts, long start, List<SourceCallEvent>? calls = null) =>
        SearchOutcome.Of(new SearchFailedMessage
        {
            MessageId = Guid.CreateVersion7(timeProvider.GetUtcNow()),
            SearchId = request.SearchId,
            SourceCode = request.Source.Code,
            ErrorCode = error.Code,
            ErrorMessage = error.Message,
            Retryable = error.Retryable,
            Calls = Capped(calls),
            DurationMs = ElapsedMs(start),
            Attempts = attempts,
            FailedAt = timeProvider.GetUtcNow(),
        });

    private int ElapsedMs(long start) => (int)Math.Min(int.MaxValue, timeProvider.GetElapsedTime(start).TotalMilliseconds);

    private static IReadOnlyList<SourceCallEvent>? Capped(List<SourceCallEvent>? calls) =>
        calls is { Count: > 0 } ? calls.Take(SourceCallRedactor.MaxEventsPerSearch).ToList() : null;

    private static SourceCallEvent CallOf(int attempt, AttemptError? error, int durationMs, TimeSpan? backoff) => new()
    {
        Attempt = attempt,
        Outcome = error is null ? SourceCallOutcomes.Succeeded : SourceCallOutcomes.Failed,
        ErrorCode = error?.Code,
        Retryable = error?.Retryable ?? false,
        Host = error?.Host,
        HttpStatus = error?.HttpStatus,
        DurationMs = durationMs,
        RetryAfterSeconds = error?.RetryAfter is { } asked ? (int)Math.Ceiling(asked.TotalSeconds) : null,
        BackoffMs = backoff is { } wait ? (int)wait.TotalMilliseconds : null,
        Detail = SourceCallRedactor.Detail(error?.Message),
        FaultKind = error?.Fault?.Kind,
        Phase = error?.Fault?.Phase,
        ExceptionType = error?.Fault?.ExceptionType,
    };

    /// <summary>What the scraper reported, else what its inner exception shows, else what its error code says by itself.</summary>
    private static SourceFault FaultOf(SourceException exception) =>
        exception.Fault
        ?? (exception.InnerException as SourceException)?.Fault
        ?? SourceFaultClassifier.Classify(exception.InnerException)
        ?? SourceFaultClassifier.ForErrorCode(exception.ErrorCode);

    /// <summary>
    /// One line per search that carried a previous result, with what it reused (ADR 0012, point 4), so reuse can be checked in
    /// the worker logs where there is no metrics backend. Only counts: never subject data.
    /// </summary>
    private void LogReuse(SearchRequestedMessage request, SourceQuery query)
    {
        if (request.Previous is not { } previous)
        {
            return;
        }

        var tally = query.Reuse;
        LogReused(
            logger,
            request.Source.Code,
            request.SearchId,
            previous.Mode,
            tally.Count(ReuseMetrics.Classification, ReuseMetrics.Reused),
            tally.Count(ReuseMetrics.Classification, ReuseMetrics.Live),
            tally.Count(ReuseMetrics.Classification, ReuseMetrics.Mismatch),
            tally.Count(ReuseMetrics.Resolution, ReuseMetrics.Reused),
            tally.Count(ReuseMetrics.Resolution, ReuseMetrics.Live),
            tally.Count(ReuseMetrics.Resolution, ReuseMetrics.Mismatch));
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "{Source} search {SearchId} reached the worker after its deadline ({ExpiresAt}); it is not run")]
    private static partial void LogExpired(ILogger logger, string source, Guid searchId, DateTimeOffset expiresAt);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Searching {Source} for search {SearchId}")]
    private static partial void LogStarting(ILogger logger, string source, Guid searchId);

    [LoggerMessage(Level = LogLevel.Information, Message = "{Source} search {SearchId} completed with {Matches} match(es) after {Attempts} attempt(s) in {DurationMs} ms")]
    private static partial void LogCompleted(ILogger logger, string source, Guid searchId, int matches, int attempts, int durationMs);

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "{Source} search {SearchId} reuse ({Mode}): classification {ClassificationReused} reused, {ClassificationLive} live, {ClassificationMismatch} mismatch; "
            + "resolution {ResolutionReused} reused, {ResolutionLive} live, {ResolutionMismatch} mismatch")]
    private static partial void LogReused(
        ILogger logger,
        string source,
        Guid searchId,
        ReuseMode mode,
        int classificationReused,
        int classificationLive,
        int classificationMismatch,
        int resolutionReused,
        int resolutionLive,
        int resolutionMismatch);

    [LoggerMessage(Level = LogLevel.Information, Message = "{Source} search {SearchId} failed with {ErrorCode} on attempt {Attempt}; retrying in {DelaySeconds} s")]
    private static partial void LogRetrying(ILogger logger, string source, Guid searchId, string errorCode, int attempt, double delaySeconds);

    [LoggerMessage(Level = LogLevel.Warning, Message = "{Source} search {SearchId} failed with {ErrorCode} after {Attempts} attempt(s): {ErrorMessage}")]
    private static partial void LogFailed(ILogger logger, string source, Guid searchId, string errorCode, int attempts, string errorMessage);

    [LoggerMessage(Level = LogLevel.Error, Message = "Unexpected error in the {Source} scraper for search {SearchId}")]
    private static partial void LogUnexpected(ILogger logger, Exception exception, string source, Guid searchId);

    [LoggerMessage(Level = LogLevel.Error, Message = "Could not store the evidences of {Source} search {SearchId}")]
    private static partial void LogEvidenceNotSaved(ILogger logger, Exception exception, string source, Guid searchId);

    private sealed record SourceLimit(int Max, SemaphoreSlim Semaphore);

    private sealed record AttemptError(string Code, string Message, bool Retryable, TimeSpan? RetryAfter = null, int? HttpStatus = null, string? Host = null, SourceFault? Fault = null);
}
