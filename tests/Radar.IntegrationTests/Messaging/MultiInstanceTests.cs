using System.Collections.Concurrent;
using System.Net;
using FvIntegrityAi.Chassis.Messaging.Kafka;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Radar.Api.Domain.Screening;
using Radar.Api.Infrastructure.Messaging;
using Radar.Api.Infrastructure.Persistence;
using Radar.Api.Notifications;
using Radar.Api.Screening;
using Radar.IntegrationTests.Support;

namespace Radar.IntegrationTests.Messaging;

/// <summary>
/// D-14 / ARCH-007: the API can run as more than one instance. Two instances of each background service (outbox relay,
/// maintenance, webhook dispatcher) on the same database never publish, expire or deliver the same item twice. The
/// per-source concurrency limit across two relays is covered by <see cref="OutboxSourceConcurrencyTests"/>.
/// </summary>
[Trait("Category", "Integration")]
public sealed class MultiInstanceTests(SqlServerFixture fixture) : IClassFixture<SqlServerFixture>
{
    private const string SecretRef = "test-secret";
    private const int Items = 24;

    [Fact]
    public async Task TwoOutboxRelaysPublishEveryMessageExactlyOnce()
    {
        await ClearAsync();
        var expected = new List<Guid>();
        for (var i = 0; i < Items; i++)
        {
            expected.Add(await SeedPendingMessageAsync());
        }

        var published = new ConcurrentBag<Guid>();
        var relays = new[] { NewRelay(published), NewRelay(published) };
        for (var round = 0; round < 12 && published.Count < Items; round++)
        {
            await Task.WhenAll(relays.Select(relay => relay.PublishBatchAsync(5, CancellationToken.None)));
        }

        Assert.Equal(Items, published.Count);
        Assert.Equal(expected.Order(), published.Order());
        await using var db = fixture.NewContext();
        Assert.Equal(0, await db.OutboxMessages.CountAsync(message => message.PublishedAt == null));
    }

    [Fact]
    public async Task TwoMaintenanceJobsExpireEverySearchAndCloseEveryScreeningOnce()
    {
        var screenings = new List<Guid>();
        await using (var setup = fixture.NewContext())
        {
            for (var i = 0; i < Items; i++)
            {
                var seeded = await ScreeningSeed.RunningAsync(setup, "OFAC");
                var searchId = seeded.Searches["OFAC"].SearchId;
                await setup.SourceSearches.IgnoreQueryFilters().Where(search => search.Id == searchId)
                    .ExecuteUpdateAsync(set => set.SetProperty(search => search.CreatedAt, DateTimeOffset.UtcNow.AddHours(-2)));
                await EnableWebhookAsync(setup, seeded.ApplicationId);
                screenings.Add(seeded.ScreeningId);
            }
        }

        var services = new[] { NewMaintenance(), NewMaintenance() };
        var rounds = await Task.WhenAll(services.Select(service => service.RunOnceAsync(CancellationToken.None)));

        Assert.Equal(Items, rounds.Sum(round => round.ExpiredSearches));
        Assert.Equal(Items, rounds.Sum(round => round.CompletedScreenings));
        await using var db = fixture.NewContext();
        Assert.All(
            await db.ScreeningRequests.IgnoreQueryFilters().Where(screening => screenings.Contains(screening.Id)).ToListAsync(),
            screening => Assert.Equal(ScreeningStatus.CompletedWithErrors, screening.Status));
        var deliveries = await db.WebhookDeliveries.IgnoreQueryFilters()
            .Where(delivery => screenings.Contains(delivery.ScreeningRequestId!.Value))
            .GroupBy(delivery => delivery.ScreeningRequestId)
            .Select(group => group.Count())
            .ToListAsync();
        Assert.Equal(Items, deliveries.Count);
        Assert.All(deliveries, count => Assert.Equal(1, count));
    }

    [Fact]
    public async Task TwoWebhookDispatchersDeliverEveryWebhookExactlyOnce()
    {
        var receiver = new FakeReceiver(HttpStatusCode.OK);
        var ids = new List<Guid>();
        for (var i = 0; i < Items; i++)
        {
            ids.Add(await SeedDeliveryAsync());
        }

        var dispatchers = new[] { NewDispatcher(receiver), NewDispatcher(receiver) };
        for (var round = 0; round < 12 && receiver.Requests.Count < Items; round++)
        {
            await Task.WhenAll(dispatchers.Select(dispatcher => dispatcher.DispatchBatchAsync(CancellationToken.None)));
        }

        var sent = receiver.Requests.Select(request => request.Headers.GetValues(WebhookSigner.DeliveryHeader).Single()).ToList();
        Assert.Equal(Items, sent.Count);
        Assert.Equal(sent.Count, sent.Distinct().Count());
        await using var db = fixture.NewContext();
        var saved = await db.WebhookDeliveries.IgnoreQueryFilters().Where(delivery => ids.Contains(delivery.Id)).ToListAsync();
        Assert.All(saved, delivery =>
        {
            Assert.Equal(WebhookStatus.Delivered, delivery.Status);
            Assert.Equal(1, delivery.Attempts);
        });
    }

    private async Task ClearAsync()
    {
        await using var db = fixture.NewContext();
        await db.OutboxMessages.ExecuteDeleteAsync();
    }

    private async Task<Guid> SeedPendingMessageAsync()
    {
        await using var db = fixture.NewContext();
        var seeded = await ScreeningSeed.RunningAsync(db, "OFAC");
        var searchId = seeded.Searches["OFAC"].SearchId;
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
        return searchId;
    }

    private static Task<int> EnableWebhookAsync(RadarDbContext db, Guid applicationId) =>
        db.Applications.IgnoreQueryFilters().Where(application => application.Id == applicationId)
            .ExecuteUpdateAsync(set => set
                .SetProperty(application => application.WebhookUrl, "https://receiver.example.com/hook")
                .SetProperty(application => application.WebhookSecretRef, SecretRef));

    private async Task<Guid> SeedDeliveryAsync()
    {
        await using var db = fixture.NewContext();
        var seeded = await ScreeningSeed.RunningAsync(db, "OFAC");
        await EnableWebhookAsync(db, seeded.ApplicationId);
        var delivery = new WebhookDelivery
        {
            Id = Guid.CreateVersion7(),
            TenantId = seeded.TenantId,
            ApplicationId = seeded.ApplicationId,
            ScreeningRequestId = seeded.ScreeningId,
            EventType = "screening.completed",
            Payload = "{\"ok\":true}",
            Status = WebhookStatus.Pending,
            NextAttemptAt = DateTimeOffset.UtcNow.AddMinutes(-1),
            CreatedAt = DateTimeOffset.UtcNow,
        };
        db.WebhookDeliveries.Add(delivery);
        await db.SaveChangesAsync();
        return delivery.Id;
    }

    private OutboxRelay NewRelay(ConcurrentBag<Guid> published) => new(
        fixture.NewServices().GetRequiredService<IServiceScopeFactory>(),
        Options.Create(new KafkaOptions()),
        Options.Create(new OutboxOptions { EnforceSourceConcurrency = false }),
        TimeProvider.System,
        NullLogger<OutboxRelay>.Instance,
        async (message, cancellationToken) =>
        {
            await Task.Delay(5, cancellationToken);
            published.Add(message.SourceSearchId!.Value);
        });

    private MaintenanceService NewMaintenance() => new(
        fixture.NewServices().GetRequiredService<IServiceScopeFactory>(),
        Options.Create(new MaintenanceOptions()),
        Options.Create(new OutboxOptions()),
        TimeProvider.System,
        NullLogger<MaintenanceService>.Instance);

    private WebhookDispatcher NewDispatcher(FakeReceiver receiver)
    {
        var options = new WebhookOptions();
        options.Secrets[SecretRef] = "a-signing-secret-for-tests";
        return new WebhookDispatcher(
            fixture.NewServices().GetRequiredService<IServiceScopeFactory>(),
            new FakeHttpClientFactory(receiver),
            Options.Create(options),
            TimeProvider.System,
            NullLogger<WebhookDispatcher>.Instance);
    }
}
