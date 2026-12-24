using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Radar.Api.Domain.Screening;
using Radar.Api.Infrastructure.Persistence;
using Radar.Api.Results;
using Radar.Contracts;
using Radar.IntegrationTests.Support;

namespace Radar.IntegrationTests.Results;

/// <summary>Runs <see cref="SearchResultsIngestor"/> against a real SQL Server: completion, failure, repeats, late messages and mismatches.</summary>
[Trait("Category", "Integration")]
public sealed class SearchResultsIngestorTests(SqlServerFixture sql) : IClassFixture<SqlServerFixture>
{
    private static SearchCompletedMessage Completed(SeededSearch search, string source = "OFAC", params FindingMessage[] findings) => new()
    {
        MessageId = Guid.NewGuid(),
        SearchId = search.SearchId,
        ResultId = search.ResultId,
        SourceCode = source,
        HasMatches = findings.Length > 0,
        MatchCount = findings.Length,
        PayloadSchemaVersion = 1,
        Payload = JsonSerializer.SerializeToElement(new { ok = true }),
        Findings = findings,
        DurationMs = 120,
        Attempts = 1,
        CompletedAt = DateTimeOffset.UtcNow,
    };

    private static SearchFailedMessage Failed(SeededSearch search, string source = "OFAC") => new()
    {
        MessageId = Guid.NewGuid(),
        SearchId = search.SearchId,
        SourceCode = source,
        ErrorCode = SearchErrorCodes.SourceUnavailable,
        ErrorMessage = "caída",
        Retryable = true,
        DurationMs = 50,
        Attempts = 2,
        FailedAt = DateTimeOffset.UtcNow,
    };

    private static FindingMessage Finding(string? type, string? severity = "high") => new()
    {
        FindingType = type!,
        Severity = severity,
        Description = "Coincidencia",
    };

    private SearchResultsIngestor Ingestor(RadarDbContext db) =>
        new(db, TimeProvider.System, NullLogger<SearchResultsIngestor>.Instance);

    [Fact]
    public async Task a_completed_search_stores_its_result_and_completes_the_screening()
    {
        await using var db = sql.NewContext();
        var seeded = await ScreeningSeed.RunningAsync(db, "OFAC");
        var search = seeded.Searches["OFAC"];

        var applied = await Ingestor(db).CompleteAsync(Completed(search, "OFAC", Finding("Sanction", "HIGH"), Finding(null)), default);

        Assert.True(applied);
        await using var check = sql.NewContext();
        Assert.Equal(SearchStatus.Completed, (await check.SourceSearches.IgnoreQueryFilters().SingleAsync(s => s.Id == search.SearchId)).Status);
        Assert.Equal(ScreeningStatus.Completed, (await check.ScreeningRequests.IgnoreQueryFilters().SingleAsync(s => s.Id == seeded.ScreeningId)).Status);
        var finding = await check.Findings.IgnoreQueryFilters().SingleAsync(f => f.SourceResultId == search.ResultId);
        Assert.Equal("High", finding.Severity);
    }

    [Fact]
    public async Task the_call_events_are_stored_redacted_and_a_redelivery_does_not_duplicate_them()
    {
        await using var db = sql.NewContext();
        var seeded = await ScreeningSeed.RunningAsync(db, "OFAC");
        var search = seeded.Searches["OFAC"];
        var calls = new[]
        {
            new SourceCallEvent { Attempt = 1, Outcome = SourceCallOutcomes.Failed, ErrorCode = "SOURCE_UNAVAILABLE", Retryable = true, Host = "api.example.org", HttpStatus = 503, DurationMs = 40, BackoffMs = 500, Detail = "GET https://api.example.org/q?name=Jane&id=123456789 for jane@example.org", FaultKind = SourceFaultKinds.SourceDown, Phase = SourceCallPhases.Response, ExceptionType = "HttpStatus:503" },
            new SourceCallEvent { Attempt = 2, Outcome = SourceCallOutcomes.Succeeded, Host = "api.example.org", HttpStatus = 200, DurationMs = 60 },
        };
        var message = Completed(search) with { Calls = calls };
        var ingestor = Ingestor(db);

        Assert.True(await ingestor.CompleteAsync(message, default));
        Assert.False(await ingestor.CompleteAsync(message, default));

        await using var check = sql.NewContext();
        var stored = await check.SourceSearchCalls.IgnoreQueryFilters().Where(c => c.SourceSearchId == search.SearchId).OrderBy(c => c.Attempt).ToListAsync();
        Assert.Equal(2, stored.Count);
        Assert.Equal("api.example.org", stored[0].Host);
        Assert.Equal(503, stored[0].HttpStatus);
        Assert.DoesNotContain("jane@example.org", stored[0].Detail);
        Assert.DoesNotContain("123456789", stored[0].Detail);
        Assert.DoesNotContain("name=Jane", stored[0].Detail);
        Assert.Equal(seeded.ScreeningId, stored[0].ScreeningRequestId);
        Assert.Equal(SourceFaultKinds.SourceDown, stored[0].FaultKind);
        Assert.Equal(SourceCallPhases.Response, stored[0].Phase);
        Assert.Equal("HttpStatus:503", stored[0].ExceptionType);
        Assert.Null(stored[1].FaultKind);
    }

    [Fact]
    public async Task a_failed_search_stores_its_call_events()
    {
        await using var db = sql.NewContext();
        var seeded = await ScreeningSeed.RunningAsync(db, "OFAC");
        var search = seeded.Searches["OFAC"];
        var message = Failed(search) with { Calls = [new SourceCallEvent { Attempt = 1, Outcome = SourceCallOutcomes.Failed, ErrorCode = "SOURCE_UNAVAILABLE", Host = "api.example.org", DurationMs = 10 }] };

        Assert.True(await Ingestor(db).FailAsync(message, default));

        await using var check = sql.NewContext();
        Assert.Equal(1, await check.SourceSearchCalls.IgnoreQueryFilters().CountAsync(c => c.SourceSearchId == search.SearchId));
    }

    [Fact]
    public async Task a_message_without_calls_is_ingested_and_stores_none()
    {
        await using var db = sql.NewContext();
        var seeded = await ScreeningSeed.RunningAsync(db, "OFAC");
        var search = seeded.Searches["OFAC"];

        Assert.True(await Ingestor(db).CompleteAsync(Completed(search), default));

        await using var check = sql.NewContext();
        Assert.False(await check.SourceSearchCalls.IgnoreQueryFilters().AnyAsync(c => c.SourceSearchId == search.SearchId));
    }

    [Fact]
    public async Task the_screening_stays_running_while_another_search_is_pending()
    {
        await using var db = sql.NewContext();
        var seeded = await ScreeningSeed.RunningAsync(db, "OFAC", "ONU");

        await Ingestor(db).CompleteAsync(Completed(seeded.Searches["OFAC"]), default);

        await using var check = sql.NewContext();
        Assert.Equal(ScreeningStatus.Running, (await check.ScreeningRequests.IgnoreQueryFilters().SingleAsync(s => s.Id == seeded.ScreeningId)).Status);
    }

    [Fact]
    public async Task a_redelivered_message_is_ignored_and_does_not_duplicate_the_result()
    {
        await using var db = sql.NewContext();
        var seeded = await ScreeningSeed.RunningAsync(db, "OFAC");
        var message = Completed(seeded.Searches["OFAC"]);
        var ingestor = Ingestor(db);

        Assert.True(await ingestor.CompleteAsync(message, default));
        Assert.False(await ingestor.CompleteAsync(message, default));

        await using var check = sql.NewContext();
        Assert.Equal(1, await check.SourceResults.IgnoreQueryFilters().CountAsync(r => r.Id == message.ResultId));
    }

    [Fact]
    public async Task a_failed_search_ends_the_screening_with_errors()
    {
        await using var db = sql.NewContext();
        var seeded = await ScreeningSeed.RunningAsync(db, "OFAC");

        Assert.True(await Ingestor(db).FailAsync(Failed(seeded.Searches["OFAC"]), default));

        await using var check = sql.NewContext();
        var search = await check.SourceSearches.IgnoreQueryFilters().SingleAsync(s => s.Id == seeded.Searches["OFAC"].SearchId);
        Assert.Equal(SearchStatus.Failed, search.Status);
        Assert.Equal(SearchErrorCodes.SourceUnavailable, search.ErrorCode);
        Assert.Equal(2, search.Attempts);
        Assert.Equal(ScreeningStatus.CompletedWithErrors, (await check.ScreeningRequests.IgnoreQueryFilters().SingleAsync(s => s.Id == seeded.ScreeningId)).Status);
    }

    [Fact]
    public async Task a_late_failure_does_not_overwrite_a_completed_search()
    {
        await using var db = sql.NewContext();
        var seeded = await ScreeningSeed.RunningAsync(db, "OFAC");
        var search = seeded.Searches["OFAC"];
        var ingestor = Ingestor(db);
        await ingestor.CompleteAsync(Completed(search), default);

        Assert.False(await ingestor.FailAsync(Failed(search), default));

        await using var check = sql.NewContext();
        Assert.Equal(SearchStatus.Completed, (await check.SourceSearches.IgnoreQueryFilters().SingleAsync(s => s.Id == search.SearchId)).Status);
    }

    [Fact]
    public async Task a_message_for_an_unknown_search_is_ignored()
    {
        await using var db = sql.NewContext();

        Assert.False(await Ingestor(db).CompleteAsync(Completed(new SeededSearch(Guid.NewGuid(), Guid.NewGuid())), default));
        Assert.False(await Ingestor(db).FailAsync(Failed(new SeededSearch(Guid.NewGuid(), Guid.NewGuid())), default));
    }

    [Fact]
    public async Task a_result_id_that_the_search_did_not_expect_is_ignored()
    {
        await using var db = sql.NewContext();
        var seeded = await ScreeningSeed.RunningAsync(db, "OFAC");
        var search = seeded.Searches["OFAC"];

        Assert.False(await Ingestor(db).CompleteAsync(Completed(search with { ResultId = Guid.NewGuid() }), default));

        await using var check = sql.NewContext();
        Assert.Equal(SearchStatus.Running, (await check.SourceSearches.IgnoreQueryFilters().SingleAsync(s => s.Id == search.SearchId)).Status);
    }

    [Fact]
    public async Task a_message_from_another_source_is_ignored()
    {
        await using var db = sql.NewContext();
        var seeded = await ScreeningSeed.RunningAsync(db, "OFAC");
        var search = seeded.Searches["OFAC"];

        Assert.False(await Ingestor(db).CompleteAsync(Completed(search, "ONU"), default));
        Assert.False(await Ingestor(db).FailAsync(Failed(search, "ONU"), default));

        await using var check = sql.NewContext();
        Assert.Equal(SearchStatus.Running, (await check.SourceSearches.IgnoreQueryFilters().SingleAsync(s => s.Id == search.SearchId)).Status);
    }
}
