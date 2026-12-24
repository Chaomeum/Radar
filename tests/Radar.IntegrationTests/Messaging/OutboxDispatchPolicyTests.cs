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
/// The relay takes the pending messages by the configured policy (ADR 0011, step 2): FIFO by default, or interactive searches
/// first with a share of each batch kept for the bulk ones, so neither class starves the other.
/// </summary>
[Trait("Category", "Integration")]
public sealed class OutboxDispatchPolicyTests(SqlServerFixture fixture) : IClassFixture<SqlServerFixture>
{
    private const int Batch = 10;
    private static readonly DateTimeOffset Start = DateTimeOffset.UtcNow.AddHours(-1);

    [Fact]
    public async Task with_the_priority_policy_an_interactive_search_created_after_the_bulk_ones_goes_out_in_the_first_batch()
    {
        await ClearAsync();
        var bulk = await SeedAsync(SearchPriority.Bulk, 30, from: 0);
        var interactive = await SeedAsync(SearchPriority.Interactive, 1, from: 100);
        var published = new ConcurrentQueue<Guid>();

        await NewRelay(published, OutboxDispatchMode.Priority).PublishBatchAsync(Batch, CancellationToken.None);

        Assert.Equal(Batch, published.Count);
        Assert.Equal(interactive[0], published.First());
        Assert.Equal(bulk.Take(Batch - 1), published.Skip(1));
    }

    [Fact]
    public async Task with_the_priority_policy_the_bulk_searches_keep_their_share_of_the_batch()
    {
        await ClearAsync();
        var bulk = await SeedAsync(SearchPriority.Bulk, 20, from: 0);
        var interactive = await SeedAsync(SearchPriority.Interactive, 20, from: 100);
        var published = new ConcurrentQueue<Guid>();

        await NewRelay(published, OutboxDispatchMode.Priority, bulkShare: 0.2).PublishBatchAsync(Batch, CancellationToken.None);

        Assert.Equal([.. interactive.Take(8), .. bulk.Take(2)], published);
    }

    [Fact]
    public async Task with_the_priority_policy_one_bulk_search_goes_out_even_when_its_share_rounds_to_zero()
    {
        await ClearAsync();
        var bulk = await SeedAsync(SearchPriority.Bulk, 5, from: 0);
        await SeedAsync(SearchPriority.Interactive, 20, from: 100);
        var published = new ConcurrentQueue<Guid>();

        await NewRelay(published, OutboxDispatchMode.Priority, bulkShare: 0.01).PublishBatchAsync(Batch, CancellationToken.None);

        Assert.Equal(Batch, published.Count);
        Assert.Equal([bulk[0]], published.Intersect(bulk));
    }

    [Fact]
    public async Task with_the_priority_policy_the_interactive_searches_take_the_share_the_bulk_ones_do_not_use()
    {
        await ClearAsync();
        var bulk = await SeedAsync(SearchPriority.Bulk, 1, from: 0);
        var interactive = await SeedAsync(SearchPriority.Interactive, 20, from: 100);
        var published = new ConcurrentQueue<Guid>();
        var relay = NewRelay(published, OutboxDispatchMode.Priority, bulkShare: 0.5);

        var first = await relay.PublishBatchAsync(Batch, CancellationToken.None);
        var second = await relay.PublishBatchAsync(Batch, CancellationToken.None);

        Assert.Equal(Batch, first);
        Assert.Equal(Batch, second);
        Assert.Equal([.. interactive.Take(9), bulk[0], .. interactive.Skip(9).Take(10)], published);
    }

    [Fact]
    public async Task with_the_priority_policy_the_bulk_searches_fill_the_batch_when_no_interactive_one_waits()
    {
        await ClearAsync();
        var bulk = await SeedAsync(SearchPriority.Bulk, 15, from: 0);
        var published = new ConcurrentQueue<Guid>();

        await NewRelay(published, OutboxDispatchMode.Priority).PublishBatchAsync(Batch, CancellationToken.None);

        Assert.Equal(bulk.Take(Batch), published);
    }

    [Fact]
    public async Task with_the_default_policy_the_relay_publishes_in_creation_order_whatever_the_class()
    {
        await ClearAsync();
        var bulk = await SeedAsync(SearchPriority.Bulk, 30, from: 0);
        var interactive = await SeedAsync(SearchPriority.Interactive, 1, from: 100);
        var published = new ConcurrentQueue<Guid>();

        await NewRelay(published, mode: null).PublishBatchAsync(Batch, CancellationToken.None);

        Assert.Equal(bulk.Take(Batch), published);
        Assert.DoesNotContain(interactive[0], published);
    }

    [Fact]
    public async Task with_the_priority_policy_a_source_at_its_limit_still_holds_its_searches_back()
    {
        await using (var db = fixture.NewContext())
        {
            await db.OutboxMessages.ExecuteDeleteAsync();
            await db.SourceSearches.IgnoreQueryFilters().ExecuteDeleteAsync();
        }

        var (limited, free) = await PrepareSourcesAsync(limit: 2);
        var held = await SeedSearchesAsync(limited, SearchPriority.Interactive, 5, from: 100);
        var others = await SeedSearchesAsync(free, SearchPriority.Bulk, 3, from: 0);
        var published = new ConcurrentQueue<Guid>();

        await NewRelay(published, OutboxDispatchMode.Priority, enforce: true).PublishBatchAsync(Batch, CancellationToken.None);

        Assert.Equal([.. held.Take(2), .. others], published);
    }

    [Fact]
    public async Task with_fair_share_a_tenant_that_queues_later_is_not_held_behind_another_tenants_run()
    {
        await ClearAsync();
        var first = await SeedAsync(SearchPriority.Bulk, 50, from: 0, tenantId: Guid.NewGuid());
        var second = await SeedAsync(SearchPriority.Bulk, 2, from: 100, tenantId: Guid.NewGuid());
        var published = new ConcurrentQueue<Guid>();

        await NewRelay(published, OutboxDispatchMode.PriorityFair).PublishBatchAsync(Batch, CancellationToken.None);

        Assert.Equal([first[0], second[0], first[1], second[1], .. first.Skip(2).Take(Batch - 4)], published);
    }

    [Fact]
    public async Task with_fair_share_the_messages_without_a_tenant_take_their_turn_too()
    {
        await ClearAsync();
        var tenant = await SeedAsync(SearchPriority.Interactive, 20, from: 0, tenantId: Guid.NewGuid());
        var untenanted = await SeedAsync(SearchPriority.Interactive, 2, from: 100);
        var published = new ConcurrentQueue<Guid>();

        await NewRelay(published, OutboxDispatchMode.PriorityFair).PublishBatchAsync(Batch, CancellationToken.None);

        Assert.Equal(Batch, published.Count);
        Assert.Equal(untenanted, published.Intersect(untenanted));
        Assert.Equal(tenant.Take(Batch - 2), published.Intersect(tenant));
    }

    [Fact]
    public async Task with_fair_share_the_interactive_searches_still_go_first_and_the_bulk_ones_keep_their_share()
    {
        await ClearAsync();
        var bulk = await SeedAsync(SearchPriority.Bulk, 20, from: 0, tenantId: Guid.NewGuid());
        var interactive = await SeedAsync(SearchPriority.Interactive, 20, from: 100, tenantId: Guid.NewGuid());
        var published = new ConcurrentQueue<Guid>();
        var relay = NewRelay(published, OutboxDispatchMode.PriorityFair, bulkShare: 0.2);

        await relay.PublishBatchAsync(Batch, CancellationToken.None);
        await relay.PublishBatchAsync(Batch, CancellationToken.None);

        Assert.Equal([.. interactive.Take(8), .. bulk.Take(2), .. interactive.Skip(8).Take(8), .. bulk.Skip(2).Take(2)], published);
    }

    [Fact]
    public async Task with_fair_share_a_source_at_its_limit_still_holds_its_searches_back()
    {
        await using (var db = fixture.NewContext())
        {
            await db.OutboxMessages.ExecuteDeleteAsync();
            await db.SourceSearches.IgnoreQueryFilters().ExecuteDeleteAsync();
        }

        var (limited, free) = await PrepareSourcesAsync(limit: 2);
        var held = await SeedSearchesAsync(limited, SearchPriority.Interactive, 5, from: 100);
        var others = await SeedSearchesAsync(free, SearchPriority.Bulk, 3, from: 0);
        var published = new ConcurrentQueue<Guid>();

        await NewRelay(published, OutboxDispatchMode.PriorityFair, enforce: true).PublishBatchAsync(Batch, CancellationToken.None);

        Assert.Equal(2, published.Intersect(held).Count());
        Assert.Equal(others, published.Intersect(others));
        Assert.Equal(5, published.Count);
    }

    private async Task ClearAsync()
    {
        await using var db = fixture.NewContext();
        await db.OutboxMessages.ExecuteDeleteAsync();
    }

    /// <summary>Messages without a search, one second apart from <paramref name="from"/> seconds after the start; their ids in creation order.</summary>
    private async Task<List<Guid>> SeedAsync(SearchPriority priority, int count, int from, Guid? tenantId = null)
    {
        await using var db = fixture.NewContext();
        var ids = new List<Guid>(count);
        for (var i = 0; i < count; i++)
        {
            var message = NewMessage(priority, Start.AddSeconds(from + i), searchId: null);
            message.TenantId = tenantId;
            db.OutboxMessages.Add(message);
            ids.Add(message.Id);
        }

        await db.SaveChangesAsync();
        return ids;
    }

    private async Task<(Guid Limited, Guid Free)> PrepareSourcesAsync(int limit)
    {
        await using var db = fixture.NewContext();
        var sources = await db.Sources.OrderBy(source => source.Code).Take(2).ToListAsync();
        sources[0].MaxConcurrency = limit;
        sources[1].MaxConcurrency = 64;
        await db.SaveChangesAsync();
        return (sources[0].Id, sources[1].Id);
    }

    /// <summary>Pending searches of a source with their outbox messages; the ids of the messages in creation order.</summary>
    private async Task<List<Guid>> SeedSearchesAsync(Guid sourceId, SearchPriority priority, int count, int from)
    {
        await using var db = fixture.NewContext();
        var code = await db.Sources.Where(source => source.Id == sourceId).Select(source => source.Code).SingleAsync();
        var ids = new List<Guid>(count);
        for (var i = 0; i < count; i++)
        {
            var seeded = await ScreeningSeed.RunningAsync(db, code);
            var searchId = seeded.Searches[code].SearchId;
            await db.SourceSearches.IgnoreQueryFilters().Where(search => search.Id == searchId)
                .ExecuteUpdateAsync(set => set.SetProperty(search => search.Status, SearchStatus.Pending));
            var message = NewMessage(priority, Start.AddSeconds(from + i), searchId);
            db.OutboxMessages.Add(message);
            await db.SaveChangesAsync();
            ids.Add(message.Id);
        }

        return ids;
    }

    private static OutboxMessage NewMessage(SearchPriority priority, DateTimeOffset createdAt, Guid? searchId) => new()
    {
        Id = Guid.CreateVersion7(),
        Topic = "radar.search.requested.http",
        MessageKey = (searchId ?? Guid.NewGuid()).ToString(),
        EventType = "search.requested",
        Payload = "{}",
        SourceSearchId = searchId,
        CreatedAt = createdAt,
        Priority = priority,
    };

    private OutboxRelay NewRelay(ConcurrentQueue<Guid> published, OutboxDispatchMode? mode, double? bulkShare = null, bool enforce = false)
    {
        var options = new OutboxOptions { EnforceSourceConcurrency = enforce };
        if (mode is { } chosen)
        {
            options.DispatchPolicy = chosen;
        }

        if (bulkShare is { } share)
        {
            options.BulkShare = share;
        }

        return new(
            fixture.NewServices().GetRequiredService<IServiceScopeFactory>(),
            Options.Create(new KafkaOptions()),
            Options.Create(options),
            TimeProvider.System,
            NullLogger<OutboxRelay>.Instance,
            (message, _) =>
            {
                published.Enqueue(message.Id);
                return Task.CompletedTask;
            });
    }
}
