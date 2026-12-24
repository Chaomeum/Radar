using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json.Nodes;
using FvIntegrityAi.Chassis.Messaging.Kafka;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Radar.Api.Domain.Screening;
using Radar.Api.Infrastructure.Messaging;
using Radar.Api.Infrastructure.Persistence;
using Radar.Api.Screening;
using Radar.Contracts;
using Radar.IntegrationTests.Support;

namespace Radar.IntegrationTests.Screening;

/// <summary>
/// With <c>Radar:Maintenance:DeadlineFromDispatch</c> the execution deadline counts from the moment the relay publishes the
/// search, the time in the outbox has its own deadline, and the relay never publishes a request whose deadline has passed.
/// </summary>
[Trait("Category", "Integration")]
public sealed class DeadlineFromDispatchTests(SqlServerFixture fixture) : IClassFixture<SqlServerFixture>
{
    private const int SearchTimeoutMinutes = 15;
    private const int QueueTimeoutMinutes = 60;

    [Fact]
    public async Task the_relay_expires_a_request_whose_deadline_passed_instead_of_publishing_it()
    {
        var seeded = await SeedPendingAsync(createdMinutesAgo: 5, expiresAt: DateTimeOffset.UtcNow.AddMinutes(-1));
        var published = new ConcurrentBag<OutboxMessage>();

        await NewRelay(published, deadlineFromDispatch: true).PublishBatchAsync(50, CancellationToken.None);

        Assert.DoesNotContain(published, message => message.SourceSearchId == seeded.SearchId);
        await using var check = fixture.NewContext();
        var search = await check.SourceSearches.IgnoreQueryFilters().SingleAsync(s => s.Id == seeded.SearchId);
        Assert.Equal(SearchStatus.Expired, search.Status);
        Assert.Equal(SearchErrorCodes.Expired, search.ErrorCode);
        Assert.Null(search.StartedAt);
        Assert.False(await check.OutboxMessages.AnyAsync(message => message.SourceSearchId == seeded.SearchId));
        var screening = await check.ScreeningRequests.IgnoreQueryFilters().SingleAsync(s => s.Id == seeded.ScreeningId);
        Assert.Equal(ScreeningStatus.CompletedWithErrors, screening.Status);
    }

    [Fact]
    public async Task the_relay_sets_the_deadline_from_the_moment_it_publishes()
    {
        var seeded = await SeedPendingAsync(createdMinutesAgo: 40, expiresAt: DateTimeOffset.UtcNow.AddMinutes(20));
        var published = new ConcurrentBag<OutboxMessage>();
        var before = DateTimeOffset.UtcNow;

        await NewRelay(published, deadlineFromDispatch: true).PublishBatchAsync(50, CancellationToken.None);

        var message = Assert.Single(published, message => message.SourceSearchId == seeded.SearchId);
        var expiresAt = ExpiresAtOf(message.Payload);
        Assert.InRange(expiresAt, before.AddMinutes(SearchTimeoutMinutes), DateTimeOffset.UtcNow.AddMinutes(SearchTimeoutMinutes));
        Assert.Equal("kept", JsonNode.Parse(message.Payload)!["other"]!.GetValue<string>());
        await using var check = fixture.NewContext();
        var search = await check.SourceSearches.IgnoreQueryFilters().SingleAsync(s => s.Id == seeded.SearchId);
        Assert.Equal(SearchStatus.Running, search.Status);
        var stored = await check.OutboxMessages.SingleAsync(row => row.SourceSearchId == seeded.SearchId);
        Assert.Equal(expiresAt, ExpiresAtOf(stored.Payload));
    }

    [Fact]
    public async Task with_the_option_off_the_relay_publishes_the_request_unchanged()
    {
        var expiresAt = DateTimeOffset.UtcNow.AddMinutes(-1);
        var seeded = await SeedPendingAsync(createdMinutesAgo: 5, expiresAt: expiresAt);
        var published = new ConcurrentBag<OutboxMessage>();

        await NewRelay(published, deadlineFromDispatch: false).PublishBatchAsync(50, CancellationToken.None);

        var message = Assert.Single(published, message => message.SourceSearchId == seeded.SearchId);
        Assert.Equal(expiresAt, ExpiresAtOf(message.Payload));
    }

    [Theory]
    [InlineData(5, SearchStatus.Running)]
    [InlineData(SearchTimeoutMinutes + 5, SearchStatus.Expired)]
    public async Task maintenance_expires_a_running_search_by_the_time_it_was_dispatched(int startedMinutesAgo, SearchStatus expected)
    {
        await using var setup = fixture.NewContext();
        var seeded = await ScreeningSeed.RunningAsync(setup, "OFAC");
        var id = seeded.Searches["OFAC"].SearchId;
        await setup.SourceSearches.IgnoreQueryFilters().Where(s => s.Id == id)
            .ExecuteUpdateAsync(set => set
                .SetProperty(s => s.CreatedAt, DateTimeOffset.UtcNow.AddMinutes(-QueueTimeoutMinutes - 30))
                .SetProperty(s => s.StartedAt, DateTimeOffset.UtcNow.AddMinutes(-startedMinutesAgo)));

        await NewMaintenance(deadlineFromDispatch: true).RunOnceAsync(CancellationToken.None);

        Assert.Equal(expected, await StatusOfAsync(id));
    }

    [Theory]
    [InlineData(SearchTimeoutMinutes + 5, SearchStatus.Pending)]
    [InlineData(QueueTimeoutMinutes + 5, SearchStatus.Expired)]
    public async Task maintenance_gives_a_queued_search_the_queue_deadline(int createdMinutesAgo, SearchStatus expected)
    {
        var seeded = await SeedPendingAsync(createdMinutesAgo, expiresAt: DateTimeOffset.UtcNow.AddMinutes(30));

        await NewMaintenance(deadlineFromDispatch: true).RunOnceAsync(CancellationToken.None);

        Assert.Equal(expected, await StatusOfAsync(seeded.SearchId));
    }

    [Fact]
    public async Task maintenance_does_not_expire_a_search_the_relay_dispatched_while_it_was_waiting()
    {
        // Past the queue deadline in the database, but its request still within its deadline: the relay publishes it while
        // maintenance has already picked it as overdue. Maintenance waits for the outbox row, then sees a fresh dispatch.
        var seeded = await SeedPendingAsync(createdMinutesAgo: QueueTimeoutMinutes + 5, expiresAt: DateTimeOffset.UtcNow.AddMinutes(10));
        var maintenance = NewMaintenance(deadlineFromDispatch: true);
        Task? round = null;
        var relay = NewRelay(
            new ConcurrentBag<OutboxMessage>(),
            deadlineFromDispatch: true,
            onPublish: async message =>
            {
                if (message.SourceSearchId == seeded.SearchId)
                {
                    round = Task.Run(() => maintenance.RunOnceAsync(CancellationToken.None));
                    await WaitUntilBlockedAsync(round);
                }
            });

        await relay.PublishBatchAsync(50, CancellationToken.None);
        await round!;

        Assert.Equal(SearchStatus.Running, await StatusOfAsync(seeded.SearchId));
    }

    private async Task<(Guid ScreeningId, Guid SearchId)> SeedPendingAsync(int createdMinutesAgo, DateTimeOffset expiresAt)
    {
        await using var db = fixture.NewContext();
        await db.OutboxMessages.ExecuteDeleteAsync();
        var seeded = await ScreeningSeed.RunningAsync(db, "OFAC");
        var searchId = seeded.Searches["OFAC"].SearchId;
        var created = DateTimeOffset.UtcNow.AddMinutes(-createdMinutesAgo);
        await db.SourceSearches.IgnoreQueryFilters().Where(search => search.Id == searchId)
            .ExecuteUpdateAsync(set => set
                .SetProperty(search => search.Status, SearchStatus.Pending)
                .SetProperty(search => search.SourceResultId, (Guid?)null)
                .SetProperty(search => search.CreatedAt, created));
        db.OutboxMessages.Add(new OutboxMessage
        {
            Id = Guid.CreateVersion7(),
            Topic = "radar.search.requested.http",
            MessageKey = searchId.ToString(),
            EventType = EventTypes.SearchRequested,
            Payload = $$"""{"expiresAt":"{{expiresAt.ToString("O", CultureInfo.InvariantCulture)}}","other":"kept"}""",
            SourceSearchId = searchId,
            CreatedAt = created,
        });
        await db.SaveChangesAsync();
        return (seeded.ScreeningId, searchId);
    }

    /// <summary>Waits until another session waits on a lock, so the race is reproduced on every run instead of by timing.</summary>
    private async Task WaitUntilBlockedAsync(Task round)
    {
        await using var db = fixture.NewContext();
        var deadline = DateTimeOffset.UtcNow.AddSeconds(30);
        while (DateTimeOffset.UtcNow < deadline)
        {
            Assert.False(round.IsCompleted, "Maintenance finished without waiting for the outbox row the relay holds.");
            var blocked = await db.Database
                .SqlQueryRaw<int>("SELECT COUNT(*) AS [Value] FROM sys.dm_exec_requests WHERE blocking_session_id <> 0")
                .SingleAsync();
            if (blocked > 0)
            {
                return;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(50));
        }

        Assert.Fail("Maintenance never waited for the outbox row the relay holds.");
    }

    private async Task<SearchStatus> StatusOfAsync(Guid searchId)
    {
        await using var db = fixture.NewContext();
        return await db.SourceSearches.IgnoreQueryFilters().Where(search => search.Id == searchId).Select(search => search.Status).SingleAsync();
    }

    private static DateTimeOffset ExpiresAtOf(string payload) =>
        JsonNode.Parse(payload)!["expiresAt"]!.GetValue<DateTimeOffset>();

    private static IOptions<MaintenanceOptions> Maintenance(bool deadlineFromDispatch) => Options.Create(new MaintenanceOptions
    {
        SearchTimeoutMinutes = SearchTimeoutMinutes,
        QueueTimeoutMinutes = QueueTimeoutMinutes,
        DeadlineFromDispatch = deadlineFromDispatch,
    });

    private OutboxRelay NewRelay(ConcurrentBag<OutboxMessage> published, bool deadlineFromDispatch, Func<OutboxMessage, Task>? onPublish = null) => new(
        fixture.NewServices().GetRequiredService<IServiceScopeFactory>(),
        Options.Create(new KafkaOptions()),
        Options.Create(new OutboxOptions { EnforceSourceConcurrency = false }),
        TimeProvider.System,
        NullLogger<OutboxRelay>.Instance,
        async (message, _) =>
        {
            published.Add(message);
            if (onPublish is not null)
            {
                await onPublish(message);
            }
        },
        Maintenance(deadlineFromDispatch));

    private MaintenanceService NewMaintenance(bool deadlineFromDispatch) => new(
        fixture.NewServices().GetRequiredService<IServiceScopeFactory>(),
        Maintenance(deadlineFromDispatch),
        Options.Create(new OutboxOptions()),
        TimeProvider.System,
        NullLogger<MaintenanceService>.Instance);
}
