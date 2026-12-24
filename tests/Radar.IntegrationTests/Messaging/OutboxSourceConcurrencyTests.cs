using System.Collections.Concurrent;
using FvIntegrityAi.Chassis.Messaging.Kafka;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Radar.Api.Domain.Screening;
using Radar.Api.Infrastructure.Messaging;
using Radar.Api.Infrastructure.Persistence;
using Radar.IntegrationTests.Support;

namespace Radar.IntegrationTests.Messaging;

/// <summary>
/// The relay is the single point that releases searches to the workers, so it enforces the catalog <c>maxConcurrency</c>
/// of each source across every worker replica (D-10): two relays on the same database never release more searches of a
/// source than it allows to run at once.
/// </summary>
[Trait("Category", "Integration")]
public sealed class OutboxSourceConcurrencyTests(SqlServerFixture fixture) : IClassFixture<SqlServerFixture>
{
    private const int Limit = 2;

    [Fact]
    public async Task TwoRelaysNeverReleaseMoreSearchesOfASourceThanItsLimit()
    {
        var (limited, free) = await PrepareSourcesAsync();
        await SeedAsync(limited, 8);
        await SeedAsync(free, 3);
        var published = new ConcurrentBag<Guid>();
        var relays = new[] { NewRelay(published, enforce: true), NewRelay(published, enforce: true) };

        for (var round = 0; round < 6; round++)
        {
            await Task.WhenAll(relays.Select(relay => relay.PublishBatchAsync(50, CancellationToken.None)));
        }

        Assert.Equal(Limit, await CountAsync(limited, SearchStatus.Running));
        Assert.Equal(6, await CountAsync(limited, SearchStatus.Pending));
        Assert.Equal(3, await CountAsync(free, SearchStatus.Running));
        Assert.Equal(Limit + 3, published.Count);
        Assert.Equal(published.Count, published.Distinct().Count());
    }

    [Fact]
    public async Task ACompletedSearchFreesASlotForTheNextOne()
    {
        var (limited, _) = await PrepareSourcesAsync();
        await SeedAsync(limited, 4);
        var published = new ConcurrentBag<Guid>();
        var relay = NewRelay(published, enforce: true);
        await relay.PublishBatchAsync(50, CancellationToken.None);
        Assert.Equal(Limit, published.Count);

        await using (var db = fixture.NewContext())
        {
            await db.SourceSearches.IgnoreQueryFilters().Where(search => search.SourceId == limited && search.Status == SearchStatus.Running)
                .Take(1)
                .ExecuteUpdateAsync(set => set.SetProperty(search => search.Status, SearchStatus.Completed));
        }

        await relay.PublishBatchAsync(50, CancellationToken.None);

        Assert.Equal(Limit + 1, published.Count);
        Assert.Equal(Limit, await CountAsync(limited, SearchStatus.Running));
    }

    [Fact]
    public async Task WithTheGateOffEverySearchIsReleased()
    {
        var (limited, _) = await PrepareSourcesAsync();
        await SeedAsync(limited, 5);
        var published = new ConcurrentBag<Guid>();

        await NewRelay(published, enforce: false).PublishBatchAsync(50, CancellationToken.None);

        Assert.Equal(5, published.Count);
    }

    [Fact]
    public async Task ABlockedSourceDoesNotHoldTheMessagesOfOtherSources()
    {
        var (limited, free) = await PrepareSourcesAsync();
        await SeedAsync(limited, 6);
        await SeedAsync(free, 1);
        var published = new ConcurrentBag<Guid>();

        // A batch smaller than the queue of the blocked source: the free source still gets through.
        var relay = NewRelay(published, enforce: true);
        for (var round = 0; round < 4; round++)
        {
            await relay.PublishBatchAsync(3, CancellationToken.None);
        }

        Assert.Equal(1, await CountAsync(free, SearchStatus.Running));
        Assert.Equal(Limit, await CountAsync(limited, SearchStatus.Running));
    }

    private async Task<(Guid Limited, Guid Free)> PrepareSourcesAsync()
    {
        await using var db = fixture.NewContext();
        var sources = await db.Sources.OrderBy(source => source.Code).Take(2).ToListAsync();
        sources[0].MaxConcurrency = Limit;
        sources[1].MaxConcurrency = 64;
        await db.SaveChangesAsync();
        await db.OutboxMessages.ExecuteDeleteAsync();
        await db.SourceSearches.IgnoreQueryFilters().ExecuteDeleteAsync();
        return (sources[0].Id, sources[1].Id);
    }

    private async Task SeedAsync(Guid sourceId, int searches)
    {
        await using var db = fixture.NewContext();
        var code = await db.Sources.Where(source => source.Id == sourceId).Select(source => source.Code).SingleAsync();
        for (var i = 0; i < searches; i++)
        {
            var seeded = await ScreeningSeed.RunningAsync(db, code);
            var searchId = seeded.Searches[code].SearchId;
            await db.SourceSearches.IgnoreQueryFilters().Where(search => search.Id == searchId)
                .ExecuteUpdateAsync(set => set.SetProperty(search => search.Status, SearchStatus.Pending));
            db.OutboxMessages.Add(new OutboxMessage
            {
                Id = Guid.CreateVersion7(),
                Topic = "radar.search.requested.http",
                MessageKey = searchId.ToString(),
                EventType = "search.requested",
                Payload = "{}",
                SourceSearchId = searchId,
                CreatedAt = DateTimeOffset.UtcNow,
            });
            await db.SaveChangesAsync();
        }
    }

    private async Task<int> CountAsync(Guid sourceId, SearchStatus status)
    {
        await using var db = fixture.NewContext();
        return await db.SourceSearches.IgnoreQueryFilters().CountAsync(search => search.SourceId == sourceId && search.Status == status);
    }

    private OutboxRelay NewRelay(ConcurrentBag<Guid> published, bool enforce) => new(
        fixture.NewServices().GetRequiredService<IServiceScopeFactory>(),
        Options.Create(new KafkaOptions()),
        Options.Create(new OutboxOptions { EnforceSourceConcurrency = enforce }),
        TimeProvider.System,
        NullLogger<OutboxRelay>.Instance,
        (message, _) =>
        {
            published.Add(message.SourceSearchId!.Value);
            return Task.CompletedTask;
        });
}
