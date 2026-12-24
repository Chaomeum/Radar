using System.Collections.Concurrent;
using System.Diagnostics.Metrics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Radar.Api.Infrastructure.Messaging;
using Radar.Api.Infrastructure.Persistence;
using Radar.Api.Screening;
using Radar.IntegrationTests.Support;

namespace Radar.IntegrationTests.Messaging;

/// <summary>Samples the pipeline against a real SQL Server: the outbox age, the searches in flight and the expired counter must reach the meter.</summary>
[Trait("Category", "Integration")]
public sealed class PipelineMonitorTests(SqlServerFixture fixture) : IClassFixture<SqlServerFixture>
{
    [Fact]
    public async Task TheSampleReportsTheOutboxBacklogAndTheOldestSearchInFlight()
    {
        await using var setup = fixture.NewContext();
        var seeded = await ScreeningSeed.RunningAsync(setup, "OFAC");
        var created = DateTimeOffset.UtcNow.AddMinutes(-20);
        await setup.SourceSearches.IgnoreQueryFilters().Where(s => s.Id == seeded.Searches["OFAC"].SearchId)
            .ExecuteUpdateAsync(set => set.SetProperty(s => s.CreatedAt, created));
        setup.OutboxMessages.AddRange(
            NewMessage(DateTimeOffset.UtcNow.AddMinutes(-10), publishedAt: null, parkedAt: null),
            NewMessage(DateTimeOffset.UtcNow.AddMinutes(-5), publishedAt: null, parkedAt: DateTimeOffset.UtcNow),
            NewMessage(DateTimeOffset.UtcNow.AddMinutes(-90), publishedAt: DateTimeOffset.UtcNow, parkedAt: null));
        await setup.SaveChangesAsync();

        var snapshot = await NewMonitor().SampleAsync(CancellationToken.None);

        Assert.Equal(1, snapshot.OutboxPending);
        Assert.Equal(1, snapshot.OutboxParked);
        Assert.InRange(snapshot.OutboxOldestAgeSeconds, 600, 700);
        Assert.Equal(1, snapshot.SearchesInFlight);
        Assert.InRange(snapshot.OldestInFlightAgeSeconds, 1200, 1300);
    }

    [Fact]
    public async Task TheGaugesAndTheExpiredCounterAreExportedByTheMeter()
    {
        await using var setup = fixture.NewContext();
        var seeded = await ScreeningSeed.RunningAsync(setup, "OFAC");
        await setup.SourceSearches.IgnoreQueryFilters().Where(s => s.Id == seeded.Searches["OFAC"].SearchId)
            .ExecuteUpdateAsync(set => set.SetProperty(s => s.CreatedAt, DateTimeOffset.UtcNow.AddMinutes(-60)));
        // The meter is static: tests running in parallel record on it from other threads while this test observes.
        var measurements = new ConcurrentDictionary<string, double>();
        using var listener = new MeterListener
        {
            InstrumentPublished = (instrument, meterListener) =>
            {
                if (instrument.Meter.Name == PipelineMetrics.MeterName)
                {
                    meterListener.EnableMeasurementEvents(instrument);
                }
            },
        };
        listener.SetMeasurementEventCallback<long>((instrument, value, _, _) => measurements.AddOrUpdate(instrument.Name, value, (_, total) => total + value));
        listener.SetMeasurementEventCallback<int>((instrument, value, _, _) => measurements[instrument.Name] = value);
        listener.SetMeasurementEventCallback<double>((instrument, value, _, _) => measurements[instrument.Name] = value);
        listener.Start();

        await NewMaintenance().RunOnceAsync(CancellationToken.None);
        await NewMonitor().SampleAsync(CancellationToken.None);
        listener.RecordObservableInstruments();

        Assert.True(measurements["radar.searches.expired"] >= 1);
        foreach (var name in new[] { "radar.outbox.pending", "radar.outbox.parked.current", "radar.outbox.oldest_age", "radar.searches.in_flight", "radar.searches.oldest_in_flight_age" })
        {
            Assert.True(measurements.ContainsKey(name), $"The meter does not export {name}.");
        }
    }

    private static OutboxMessage NewMessage(DateTimeOffset createdAt, DateTimeOffset? publishedAt, DateTimeOffset? parkedAt) => new()
    {
        Id = Guid.CreateVersion7(),
        Topic = "radar.search.requested.http",
        MessageKey = "k",
        EventType = "search.requested",
        Payload = "{}",
        CreatedAt = createdAt,
        PublishedAt = publishedAt,
        ParkedAt = parkedAt,
    };

    private PipelineMonitor NewMonitor() => new(
        fixture.NewServices().GetRequiredService<IServiceScopeFactory>(),
        Options.Create(new PipelineMonitorOptions()),
        TimeProvider.System,
        NullLogger<PipelineMonitor>.Instance);

    private MaintenanceService NewMaintenance() => new(
        fixture.NewServices().GetRequiredService<IServiceScopeFactory>(),
        Options.Create(new MaintenanceOptions()),
        Options.Create(new OutboxOptions()),
        TimeProvider.System,
        NullLogger<MaintenanceService>.Instance);
}
