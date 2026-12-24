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

/// <summary>Runs one round of <see cref="MaintenanceService"/> against a real SQL Server: expiry of stuck searches and the outbox purge.</summary>
[Trait("Category", "Integration")]
public sealed class MaintenanceServiceTests(SqlServerFixture fixture) : IClassFixture<SqlServerFixture>
{
    [Fact]
    public async Task RunOnce_ExpiresOldSearches_DiscardsTheirMessagesAndClosesTheScreening()
    {
        await using var setup = fixture.NewContext();
        var seeded = await ScreeningSeed.RunningAsync(setup, "OFAC");
        var search = seeded.Searches["OFAC"];
        await Backdate(setup, search.SearchId, minutes: 60);
        setup.OutboxMessages.Add(NewMessage(search.SearchId, publishedAt: null));
        await setup.SaveChangesAsync();

        var round = await NewService().RunOnceAsync(CancellationToken.None);

        Assert.True(round.ExpiredSearches >= 1);
        await using var check = fixture.NewContext();
        var expired = await check.SourceSearches.IgnoreQueryFilters().SingleAsync(s => s.Id == search.SearchId);
        Assert.Equal(SearchStatus.Expired, expired.Status);
        Assert.Equal("Expired", expired.ErrorCode);
        Assert.False(await check.OutboxMessages.AnyAsync(message => message.SourceSearchId == search.SearchId));
        var screening = await check.ScreeningRequests.IgnoreQueryFilters().SingleAsync(s => s.Id == seeded.ScreeningId);
        Assert.Equal(ScreeningStatus.CompletedWithErrors, screening.Status);
    }

    [Fact]
    public async Task RunOnce_PurgesOnlyTheCallLogPastItsRetention()
    {
        await using var setup = fixture.NewContext();
        var seeded = await ScreeningSeed.RunningAsync(setup, "OFAC");
        var search = seeded.Searches["OFAC"];
        var old = Guid.NewGuid();
        var recent = Guid.NewGuid();
        foreach (var (id, age) in new[] { (old, 40), (recent, 1) })
        {
            setup.SourceSearchCalls.Add(new SourceSearchCall
            {
                Id = id,
                TenantId = Guid.NewGuid(),
                ScreeningRequestId = seeded.ScreeningId,
                SourceSearchId = search.SearchId,
                SourceCode = "OFAC",
                Attempt = id == old ? 1 : 2,
                Outcome = SourceCallOutcomes.Succeeded,
                DurationMs = 5,
                CreatedAt = DateTimeOffset.UtcNow.AddDays(-age),
            });
        }

        await setup.SaveChangesAsync();

        await NewService().RunOnceAsync(CancellationToken.None);

        await using var check = fixture.NewContext();
        Assert.False(await check.SourceSearchCalls.IgnoreQueryFilters().AnyAsync(c => c.Id == old));
        Assert.True(await check.SourceSearchCalls.IgnoreQueryFilters().AnyAsync(c => c.Id == recent));
    }

    [Fact]
    public async Task RunOnce_KeepsRecentSearchesRunning()
    {
        await using var setup = fixture.NewContext();
        var seeded = await ScreeningSeed.RunningAsync(setup, "OFAC");

        await NewService().RunOnceAsync(CancellationToken.None);

        await using var check = fixture.NewContext();
        var search = await check.SourceSearches.IgnoreQueryFilters().SingleAsync(s => s.Id == seeded.Searches["OFAC"].SearchId);
        Assert.Equal(SearchStatus.Running, search.Status);
    }

    [Fact]
    public async Task RunOnce_DoesNotTouchSearchesThatAlreadyEnded()
    {
        await using var setup = fixture.NewContext();
        var seeded = await ScreeningSeed.RunningAsync(setup, "OFAC");
        var id = seeded.Searches["OFAC"].SearchId;
        await Backdate(setup, id, minutes: 60);
        await setup.SourceSearches.IgnoreQueryFilters().Where(s => s.Id == id)
            .ExecuteUpdateAsync(set => set.SetProperty(s => s.Status, SearchStatus.Completed));

        await NewService().RunOnceAsync(CancellationToken.None);

        await using var check = fixture.NewContext();
        var search = await check.SourceSearches.IgnoreQueryFilters().SingleAsync(s => s.Id == id);
        Assert.Equal(SearchStatus.Completed, search.Status);
    }

    [Fact]
    public async Task RunOnce_PurgesOldPublishedMessagesOnly()
    {
        await using var setup = fixture.NewContext();
        var old = NewMessage(null, publishedAt: DateTimeOffset.UtcNow.AddDays(-30));
        var recent = NewMessage(null, publishedAt: DateTimeOffset.UtcNow.AddHours(-1));
        var unpublished = NewMessage(null, publishedAt: null);
        setup.OutboxMessages.AddRange(old, recent, unpublished);
        await setup.SaveChangesAsync();

        var round = await NewService().RunOnceAsync(CancellationToken.None);

        Assert.True(round.PurgedMessages >= 1);
        await using var check = fixture.NewContext();
        Assert.False(await check.OutboxMessages.AnyAsync(message => message.Id == old.Id));
        Assert.True(await check.OutboxMessages.AnyAsync(message => message.Id == recent.Id));
        Assert.True(await check.OutboxMessages.AnyAsync(message => message.Id == unpublished.Id));
    }

    [Fact]
    public async Task RunOnce_ReleasesIdempotencyKeysOlderThanTheRetentionOnly()
    {
        await using var setup = fixture.NewContext();
        var stale = await ScreeningSeed.RunningAsync(setup, "OFAC");
        var fresh = await ScreeningSeed.RunningAsync(setup, "OFAC");
        await setup.ScreeningRequests.IgnoreQueryFilters().Where(s => s.Id == stale.ScreeningId)
            .ExecuteUpdateAsync(set => set.SetProperty(s => s.IdempotencyKey, "old-key").SetProperty(s => s.RequestedAt, DateTimeOffset.UtcNow.AddHours(-25)));
        await setup.ScreeningRequests.IgnoreQueryFilters().Where(s => s.Id == fresh.ScreeningId)
            .ExecuteUpdateAsync(set => set.SetProperty(s => s.IdempotencyKey, "new-key").SetProperty(s => s.RequestedAt, DateTimeOffset.UtcNow.AddHours(-1)));

        var round = await NewService().RunOnceAsync(CancellationToken.None);

        Assert.True(round.ReleasedKeys >= 1);
        await using var check = fixture.NewContext();
        Assert.Null((await check.ScreeningRequests.IgnoreQueryFilters().SingleAsync(s => s.Id == stale.ScreeningId)).IdempotencyKey);
        Assert.Equal("new-key", (await check.ScreeningRequests.IgnoreQueryFilters().SingleAsync(s => s.Id == fresh.ScreeningId)).IdempotencyKey);
    }

    private static Task<int> Backdate(RadarDbContext db, Guid searchId, int minutes)
    {
        var created = DateTimeOffset.UtcNow.AddMinutes(-minutes);
        return db.SourceSearches.IgnoreQueryFilters().Where(s => s.Id == searchId)
            .ExecuteUpdateAsync(set => set.SetProperty(s => s.CreatedAt, created));
    }

    private static OutboxMessage NewMessage(Guid? searchId, DateTimeOffset? publishedAt) => new()
    {
        Id = Guid.CreateVersion7(),
        Topic = "radar.search.requested.http",
        MessageKey = "k",
        EventType = "search.requested",
        Payload = "{}",
        SourceSearchId = searchId,
        CreatedAt = DateTimeOffset.UtcNow.AddDays(-31),
        PublishedAt = publishedAt,
    };

    private MaintenanceService NewService() => new(
        fixture.NewServices().GetRequiredService<IServiceScopeFactory>(),
        Options.Create(new MaintenanceOptions()),
        Options.Create(new OutboxOptions()),
        TimeProvider.System,
        NullLogger<MaintenanceService>.Instance);
}
