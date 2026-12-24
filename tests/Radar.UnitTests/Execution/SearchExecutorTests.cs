using System.Collections.Concurrent;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Radar.Contracts;
using Radar.Execution;
using Radar.Execution.Evidences;
using Radar.Sources;

namespace Radar.UnitTests.Execution;

/// <summary>Covers the success, failure, retry and redelivery paths of <see cref="SearchExecutor"/>.</summary>
public sealed class SearchExecutorTests
{
    private static readonly SearchRequestedMessage Request = RequestFor("OFAC");

    private static SearchRequestedMessage RequestFor(string code, int timeoutSeconds = 30, int maxConcurrency = 2) => new()
    {
        MessageId = Guid.NewGuid(),
        SearchId = Guid.Parse("11111111-1111-1111-1111-111111111111"),
        ResultId = Guid.Parse("22222222-2222-2222-2222-222222222222"),
        ScreeningRequestId = Guid.NewGuid(),
        TenantCode = "acme",
        RequestedAt = DateTimeOffset.Parse("2026-01-01T00:00:00Z"),
        Source = new SourceDescriptor { Code = code, TimeoutSeconds = timeoutSeconds, MaxConcurrency = maxConcurrency, PayloadSchemaVersion = 1 },
        Subject = new SubjectDescriptor { Id = Guid.NewGuid(), Type = SubjectType.Company, Name = "ACME SAC", Country = "PE", TaxId = "20123456789" },
    };

    private static SourceScrapeResult Scraped(int evidences = 1) => new()
    {
        HasMatches = true,
        MatchCount = 1,
        Summary = "una coincidencia",
        PayloadSchemaVersion = 1,
        Payload = JsonSerializer.SerializeToElement(new { hit = true }),
        Evidences = Enumerable.Range(0, evidences).Select(i => new CapturedEvidence("html", [1, 2, 3], $"https://example.test/{i}")).ToList(),
    };

    private static SearchExecutor Executor(
        ISourceScraper? scraper, FakeEvidenceStore? store = null, int maxAttempts = 2, int maxProcessingSeconds = 270, TimeProvider? clock = null, ILogger<SearchExecutor>? logger = null, bool captureCalls = false)
    {
        var options = Options.Create(new WorkerOptions { MaxAttempts = maxAttempts, RetryDelaySeconds = 0, MaxProcessingSeconds = maxProcessingSeconds });
        var diagnostics = Options.Create(new DiagnosticsOptions { CaptureCalls = captureCalls });
        var registry = new SourceScraperRegistry(scraper is null ? [] : [scraper]);
        return new SearchExecutor(registry, store ?? new FakeEvidenceStore(), options, diagnostics, clock ?? TimeProvider.System, logger ?? NullLogger<SearchExecutor>.Instance);
    }

    [Theory]
    [InlineData(10, null, 0.0, 5.0)]
    [InlineData(10, null, 0.5, 7.5)]
    [InlineData(10, null, 0.999, 9.995)]
    [InlineData(10, 30.0, 0.0, 30.0)]
    [InlineData(10, 30.0, 0.5, 32.5)]
    [InlineData(0, 30.0, 0.7, 30.0)]
    [InlineData(10, 2.0, 0.0, 5.0)]
    public void the_retry_wait_has_jitter_and_never_comes_before_what_the_source_asked(int backoffSeconds, double? retryAfterSeconds, double jitterSample, double expectedSeconds)
    {
        var retryAfter = retryAfterSeconds is { } seconds ? TimeSpan.FromSeconds(seconds) : (TimeSpan?)null;

        var delay = SearchExecutor.RetryDelay(TimeSpan.FromSeconds(backoffSeconds), retryAfter, jitterSample);

        Assert.Equal(expectedSeconds, delay.TotalSeconds, precision: 6);
    }

    [Fact]
    public async Task a_rate_limited_search_waits_what_the_source_asked_before_retrying()
    {
        var clock = new RecordingTimeProvider();
        var scraper = new ScriptedScraper("OFAC", call => call == 1
            ? throw new SourceException(SearchErrorCodes.RateLimited, "429", retryable: true) { RetryAfter = TimeSpan.FromMilliseconds(200) }
            : Scraped());

        var outcome = await Executor(scraper, clock: clock).ExecuteAsync(Request, CancellationToken.None);

        Assert.Equal(2, Assert.IsType<SearchCompletedMessage>(outcome.Completed).Attempts);
        Assert.Contains(TimeSpan.FromMilliseconds(200), clock.Timers);
    }

    [Fact]
    public async Task a_retry_after_beyond_the_processing_budget_fails_without_waiting_or_retrying()
    {
        var clock = new RecordingTimeProvider();
        var scraper = new ScriptedScraper("OFAC", _ => throw new SourceException(SearchErrorCodes.RateLimited, "429", retryable: true) { RetryAfter = TimeSpan.FromMinutes(10) });

        var outcome = await Executor(scraper, maxAttempts: 5, clock: clock).ExecuteAsync(Request, CancellationToken.None);

        var failed = Assert.IsType<SearchFailedMessage>(outcome.Failed);
        Assert.Equal(SearchErrorCodes.RateLimited, failed.ErrorCode);
        Assert.True(failed.Retryable);
        Assert.Equal(1, scraper.Calls);
        Assert.DoesNotContain(TimeSpan.FromMinutes(10), clock.Timers);
    }

    [Fact]
    public async Task attempts_are_not_recorded_unless_call_capture_is_on()
    {
        var scraper = new ScriptedScraper("OFAC", _ => Scraped());

        var outcome = await Executor(scraper).ExecuteAsync(Request, CancellationToken.None);

        Assert.Null(Assert.IsType<SearchCompletedMessage>(outcome.Completed).Calls);
    }

    [Fact]
    public async Task a_retried_search_records_one_event_per_attempt_with_the_backoff_between_them()
    {
        var scraper = new ScriptedScraper("OFAC", call => call == 1
            ? throw new SourceException(SearchErrorCodes.RateLimited, "429", retryable: true) { RetryAfter = TimeSpan.FromMilliseconds(200), HttpStatus = 429, Host = "api.example.org" }
            : Scraped());

        var outcome = await Executor(scraper, clock: new RecordingTimeProvider(), captureCalls: true).ExecuteAsync(Request, CancellationToken.None);

        var calls = Assert.IsType<SearchCompletedMessage>(outcome.Completed).Calls!;
        Assert.Equal(2, calls.Count);
        Assert.Equal(SourceCallOutcomes.Failed, calls[0].Outcome);
        Assert.Equal(SearchErrorCodes.RateLimited, calls[0].ErrorCode);
        Assert.True(calls[0].Retryable);
        Assert.Equal(429, calls[0].HttpStatus);
        Assert.Equal("api.example.org", calls[0].Host);
        Assert.Equal(1, calls[0].RetryAfterSeconds);
        Assert.True(calls[0].BackoffMs >= 200);
        Assert.Equal(SourceCallOutcomes.Succeeded, calls[1].Outcome);
        Assert.Null(calls[1].ErrorCode);
        Assert.Null(calls[1].BackoffMs);
        Assert.Equal([1, 2], calls.Select(call => call.Attempt));
    }

    [Fact]
    public async Task a_failed_search_records_its_attempts_with_a_redacted_detail()
    {
        var scraper = new ScriptedScraper("OFAC", _ => throw new SourceException(
            SearchErrorCodes.ParseError, "Bad page https://api.example.org/people/20123456789?q=secret for ana@example.org", retryable: false));

        var outcome = await Executor(scraper, captureCalls: true).ExecuteAsync(Request, CancellationToken.None);

        var call = Assert.Single(Assert.IsType<SearchFailedMessage>(outcome.Failed).Calls!);
        Assert.Equal(SearchErrorCodes.ParseError, call.ErrorCode);
        Assert.Null(call.BackoffMs);
        Assert.Equal("Bad page api.example.org for [email]", call.Detail);
    }

    [Fact]
    public async Task a_failed_attempt_records_whose_fault_it_was_without_the_exception_message()
    {
        var scraper = new ScriptedScraper("OFAC", _ => throw new SourceException(
            SearchErrorCodes.SourceUnavailable, "down", retryable: false)
        { Fault = new SourceFault(SourceFaultKinds.SourceDown, SourceCallPhases.Connect, "SocketException:ConnectionRefused") });

        var outcome = await Executor(scraper, captureCalls: true).ExecuteAsync(Request, CancellationToken.None);

        var call = Assert.Single(Assert.IsType<SearchFailedMessage>(outcome.Failed).Calls!);
        Assert.Equal(SourceFaultKinds.SourceDown, call.FaultKind);
        Assert.Equal(SourceCallPhases.Connect, call.Phase);
        Assert.Equal("SocketException:ConnectionRefused", call.ExceptionType);
    }

    [Fact]
    public async Task an_error_without_a_fault_falls_back_to_the_default_of_its_code()
    {
        var scraper = new ScriptedScraper("OFAC", _ => throw new SourceException(SearchErrorCodes.ParseError, "bad page", retryable: false));

        var outcome = await Executor(scraper, captureCalls: true).ExecuteAsync(Request, CancellationToken.None);

        var call = Assert.Single(Assert.IsType<SearchFailedMessage>(outcome.Failed).Calls!);
        Assert.Equal(SourceFaultKinds.Changed, call.FaultKind);
        Assert.Equal(SourceCallPhases.Parse, call.Phase);
    }

    [Fact]
    public async Task an_unexpected_exception_in_our_code_is_our_fault()
    {
        var scraper = new ScriptedScraper("OFAC", _ => throw new InvalidOperationException("boom"));

        var outcome = await Executor(scraper, captureCalls: true).ExecuteAsync(Request, CancellationToken.None);

        var call = Assert.Single(Assert.IsType<SearchFailedMessage>(outcome.Failed).Calls!);
        Assert.Equal(SourceFaultKinds.Ours, call.FaultKind);
        Assert.Equal(nameof(InvalidOperationException), call.ExceptionType);
    }

    [Fact]
    public async Task a_search_that_succeeds_completes_with_its_stored_evidences()
    {
        var scraper = new ScriptedScraper("OFAC", _ => Scraped(evidences: 2));

        var outcome = await Executor(scraper).ExecuteAsync(Request, CancellationToken.None);

        var completed = Assert.IsType<SearchCompletedMessage>(outcome.Completed);
        Assert.Null(outcome.Failed);
        Assert.Equal(Request.SearchId, completed.SearchId);
        Assert.Equal(Request.ResultId, completed.ResultId);
        Assert.Equal(1, completed.Attempts);
        Assert.True(completed.HasMatches);
        Assert.Equal(2, completed.Evidences.Count);
        Assert.False(completed.IsPartial);
    }

    [Fact]
    public async Task a_partial_result_of_the_source_completes_flagged_as_partial()
    {
        var scraper = new ScriptedScraper("OFAC", _ => Scraped() with { IsPartial = true });

        var outcome = await Executor(scraper).ExecuteAsync(Request, CancellationToken.None);

        Assert.True(Assert.IsType<SearchCompletedMessage>(outcome.Completed).IsPartial);
    }

    [Fact]
    public async Task a_request_past_its_deadline_is_not_run_and_fails_as_expired()
    {
        var calls = 0;
        var scraper = new ScriptedScraper("OFAC", _ => { calls++; return Scraped(); });
        var request = RequestFor("OFAC") with { ExpiresAt = DateTimeOffset.UtcNow.AddMinutes(-1) };

        var outcome = await Executor(scraper).ExecuteAsync(request, CancellationToken.None);

        var failed = Assert.IsType<SearchFailedMessage>(outcome.Failed);
        Assert.Equal(SearchErrorCodes.Expired, failed.ErrorCode);
        Assert.False(failed.Retryable);
        Assert.Equal(0, calls);
    }

    [Fact]
    public async Task a_source_this_worker_does_not_have_fails_without_retrying()
    {
        var outcome = await Executor(scraper: null).ExecuteAsync(RequestFor("NOPE"), CancellationToken.None);

        var failed = Assert.IsType<SearchFailedMessage>(outcome.Failed);
        Assert.Equal(SearchErrorCodes.UnsupportedSource, failed.ErrorCode);
        Assert.False(failed.Retryable);
        Assert.Equal(0, failed.Attempts);
    }

    [Fact]
    public async Task a_retryable_error_is_retried_and_the_search_then_completes()
    {
        var scraper = new ScriptedScraper("OFAC", call => call == 1
            ? throw new SourceException(SearchErrorCodes.SourceUnavailable, "caída", retryable: true)
            : Scraped());

        var outcome = await Executor(scraper).ExecuteAsync(Request, CancellationToken.None);

        Assert.Equal(2, Assert.IsType<SearchCompletedMessage>(outcome.Completed).Attempts);
        Assert.Equal(2, scraper.Calls);
    }

    [Fact]
    public async Task a_retryable_error_that_persists_fails_after_the_attempts_allowed()
    {
        var scraper = new ScriptedScraper("OFAC", _ => throw new SourceException(SearchErrorCodes.SourceUnavailable, "caída", retryable: true));

        var outcome = await Executor(scraper, maxAttempts: 3).ExecuteAsync(Request, CancellationToken.None);

        var failed = Assert.IsType<SearchFailedMessage>(outcome.Failed);
        Assert.Equal(3, failed.Attempts);
        Assert.Equal(3, scraper.Calls);
        Assert.True(failed.Retryable);
        Assert.Equal(SearchErrorCodes.SourceUnavailable, failed.ErrorCode);
    }

    [Fact]
    public async Task an_error_that_is_not_retryable_fails_at_the_first_attempt()
    {
        var scraper = new ScriptedScraper("OFAC", _ => throw new SourceException(SearchErrorCodes.ParseError, "formato", retryable: false));

        var outcome = await Executor(scraper, maxAttempts: 5).ExecuteAsync(Request, CancellationToken.None);

        var failed = Assert.IsType<SearchFailedMessage>(outcome.Failed);
        Assert.Equal(1, failed.Attempts);
        Assert.False(failed.Retryable);
    }

    [Fact]
    public async Task an_unexpected_exception_becomes_a_worker_error_instead_of_escaping()
    {
        var scraper = new ScriptedScraper("OFAC", _ => throw new InvalidOperationException("boom"));

        var outcome = await Executor(scraper).ExecuteAsync(Request, CancellationToken.None);

        var failed = Assert.IsType<SearchFailedMessage>(outcome.Failed);
        Assert.Equal(SearchErrorCodes.WorkerError, failed.ErrorCode);
        Assert.False(failed.Retryable);
        Assert.Equal(1, scraper.Calls);
    }

    [Fact]
    public async Task a_source_that_does_not_answer_in_time_fails_with_a_timeout()
    {
        var scraper = new ScriptedScraper("OFAC", _ => Scraped()) { Hang = true };

        var outcome = await Executor(scraper, maxAttempts: 1).ExecuteAsync(RequestFor("OFAC", timeoutSeconds: 1), CancellationToken.None);

        var failed = Assert.IsType<SearchFailedMessage>(outcome.Failed);
        Assert.Equal(SearchErrorCodes.Timeout, failed.ErrorCode);
        Assert.True(failed.Retryable);
    }

    [Fact]
    public async Task evidence_that_cannot_be_stored_fails_the_search_as_retryable()
    {
        var store = new FakeEvidenceStore { Fail = true };

        var outcome = await Executor(new ScriptedScraper("OFAC", _ => Scraped()), store).ExecuteAsync(Request, CancellationToken.None);

        var failed = Assert.IsType<SearchFailedMessage>(outcome.Failed);
        Assert.Equal(SearchErrorCodes.WorkerError, failed.ErrorCode);
        Assert.True(failed.Retryable);
    }

    [Fact]
    public async Task a_shutdown_is_thrown_so_the_message_is_read_again()
    {
        using var shutdown = new CancellationTokenSource();
        await shutdown.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => Executor(new ScriptedScraper("OFAC", _ => Scraped())).ExecuteAsync(Request, shutdown.Token));
    }

    [Fact]
    public async Task a_redelivered_message_gives_the_same_identifiers_and_evidence_paths()
    {
        var executor = Executor(new ScriptedScraper("OFAC", _ => Scraped()));

        var first = (await executor.ExecuteAsync(Request, CancellationToken.None)).Completed!;
        var second = (await executor.ExecuteAsync(Request, CancellationToken.None)).Completed!;

        Assert.Equal((first.SearchId, first.ResultId), (second.SearchId, second.ResultId));
        Assert.Equal(first.Evidences.Select(e => e.BlobPath), second.Evidences.Select(e => e.BlobPath));
    }

    [Fact]
    public async Task a_catalog_change_of_max_concurrency_applies_to_the_next_searches_without_a_restart()
    {
        var scraper = new GatedScraper("OFAC");
        var executor = Executor(scraper);

        var firstWave = Enumerable.Range(0, 3).Select(_ => executor.ExecuteAsync(RequestFor("OFAC", maxConcurrency: 1), CancellationToken.None)).ToList();
        await scraper.WaitUntilAsync(inFlight: 1);
        await Task.Delay(100);
        Assert.Equal(1, scraper.Peak);
        scraper.Open();
        await Task.WhenAll(firstWave);
        scraper.Close();

        var secondWave = Enumerable.Range(0, 3).Select(_ => executor.ExecuteAsync(RequestFor("OFAC", maxConcurrency: 3), CancellationToken.None)).ToList();
        await scraper.WaitUntilAsync(inFlight: 3);
        Assert.Equal(3, scraper.Peak);
        scraper.Open();
        await Task.WhenAll(secondWave);
    }

    [Fact]
    public async Task the_previous_result_of_the_request_reaches_the_scraper()
    {
        var scraper = new ScriptedScraper("AM", _ => Scraped());
        var previous = new PreviousResultDescriptor
        {
            RetrievedAt = DateTimeOffset.Parse("2025-12-01T00:00:00Z"),
            PayloadSchemaVersion = 1,
            Payload = JsonSerializer.SerializeToElement(new { articles = Array.Empty<object>() }),
            Mode = ReuseMode.Shadow,
        };

        await Executor(scraper).ExecuteAsync(RequestFor("AM") with { Previous = previous }, CancellationToken.None);

        Assert.Same(previous, scraper.LastQuery?.Previous);
    }

    [Fact]
    public async Task a_search_with_a_previous_result_logs_one_line_with_its_reuse_counts_and_no_subject_data()
    {
        var scraper = new ScriptedScraper("AM", _ => Scraped())
        {
            OnSearch = query =>
            {
                ReuseMetrics.Item(query, ReuseMetrics.Classification, ReuseMetrics.Reused);
                ReuseMetrics.Item(query, ReuseMetrics.Classification, ReuseMetrics.Reused);
                ReuseMetrics.Item(query, ReuseMetrics.Classification, ReuseMetrics.Live);
                ReuseMetrics.Item(query, ReuseMetrics.Resolution, ReuseMetrics.Reused);
                ReuseMetrics.Item(query, ReuseMetrics.Resolution, ReuseMetrics.Mismatch);
            },
        };
        var previous = new PreviousResultDescriptor
        {
            RetrievedAt = DateTimeOffset.Parse("2025-12-01T00:00:00Z"),
            PayloadSchemaVersion = 1,
            Payload = JsonSerializer.SerializeToElement(new { articles = Array.Empty<object>() }),
            Mode = ReuseMode.On,
        };
        var logger = new RecordingLogger();
        var request = RequestFor("AM") with { Previous = previous };

        await Executor(scraper, logger: logger).ExecuteAsync(request, CancellationToken.None);
        await Executor(new ScriptedScraper("AM", _ => Scraped()), logger: logger).ExecuteAsync(RequestFor("AM"), CancellationToken.None);

        var line = Assert.Single(logger.Lines, line => line.Message.Contains("reuse", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(LogLevel.Information, line.Level);
        Assert.Equal(
            "AM search 11111111-1111-1111-1111-111111111111 reuse (On): classification 2 reused, 1 live, 0 mismatch; resolution 1 reused, 0 live, 1 mismatch",
            line.Message);
        Assert.DoesNotContain(request.Subject.Name, line.Message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(request.Subject.TaxId!, line.Message, StringComparison.Ordinal);
    }

    private sealed class RecordingLogger : ILogger<SearchExecutor>
    {
        private readonly ConcurrentQueue<(LogLevel Level, string Message)> _lines = new();

        public IReadOnlyCollection<(LogLevel Level, string Message)> Lines => _lines;

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            _lines.Enqueue((logLevel, formatter(state, exception)));
    }

    private sealed class RecordingTimeProvider : TimeProvider
    {
        private readonly ConcurrentQueue<TimeSpan> _timers = new();

        public IReadOnlyCollection<TimeSpan> Timers => _timers;

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            _timers.Enqueue(dueTime);
            return TimeProvider.System.CreateTimer(callback, state, dueTime, period);
        }
    }

    private sealed class GatedScraper(string code) : ISourceScraper
    {
        private TaskCompletionSource _gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _inFlight;

        public int Peak { get; private set; }

        public string SourceCode => code;

        public void Open() => _gate.TrySetResult();

        public void Close()
        {
            _gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            Peak = 0;
        }

        public async Task WaitUntilAsync(int inFlight)
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            while (Volatile.Read(ref _inFlight) < inFlight)
            {
                await Task.Delay(10, timeout.Token);
            }
        }

        public async Task<SourceScrapeResult> SearchAsync(SourceQuery query, CancellationToken cancellationToken)
        {
            var now = Interlocked.Increment(ref _inFlight);
            lock (this)
            {
                Peak = Math.Max(Peak, now);
            }

            try
            {
                await _gate.Task.WaitAsync(cancellationToken);
                return Scraped();
            }
            finally
            {
                Interlocked.Decrement(ref _inFlight);
            }
        }
    }

    private sealed class ScriptedScraper(string code, Func<int, SourceScrapeResult> script) : ISourceScraper
    {
        public int Calls { get; private set; }

        public bool Hang { get; init; }

        public SourceQuery? LastQuery { get; private set; }

        public Action<SourceQuery>? OnSearch { get; init; }

        public string SourceCode => code;

        public async Task<SourceScrapeResult> SearchAsync(SourceQuery query, CancellationToken cancellationToken)
        {
            Calls++;
            LastQuery = query;
            OnSearch?.Invoke(query);
            if (Hang)
            {
                await Task.Delay(Timeout.Infinite, cancellationToken);
            }

            return script(Calls);
        }
    }

    private sealed class FakeEvidenceStore : IEvidenceStore
    {
        public bool Fail { get; init; }

        public Task<EvidenceMessage> SaveAsync(EvidenceLocation location, CapturedEvidence evidence, CancellationToken cancellationToken) =>
            Fail
                ? throw new IOException("storage down")
                : Task.FromResult(new EvidenceMessage
                {
                    Kind = evidence.Kind,
                    BlobPath = $"{location.TenantCode}/{location.ResultId}/{location.Index}",
                    ContentHash = "hash",
                    SourceUrl = evidence.SourceUrl,
                });
    }
}
