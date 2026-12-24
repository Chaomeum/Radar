using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Radar.Api.Domain.Screening;
using Radar.Api.Infrastructure.Persistence;

namespace Radar.Api.Infrastructure.Messaging;

/// <summary>
/// Samples the outbox and the searches in flight on a timer and publishes the result through <see cref="PipelineMetrics"/>,
/// so a stuck relay, a dead worker or a growing queue is visible before users complain.
/// </summary>
public sealed partial class PipelineMonitor(
    IServiceScopeFactory scopes,
    IOptions<PipelineMonitorOptions> options,
    TimeProvider clock,
    ILogger<PipelineMonitor> logger) : BackgroundService
{
    /// <summary>Takes one sample from the database.</summary>
    /// <param name="cancellationToken">Cancels the queries.</param>
    /// <returns>The snapshot, which is also the one the gauges report from now on.</returns>
    internal async Task<PipelineSnapshot> SampleAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<RadarDbContext>();
        var now = clock.GetUtcNow();

        var pending = db.OutboxMessages.AsNoTracking().Where(message => message.PublishedAt == null && message.ParkedAt == null);
        var pendingCount = await pending.CountAsync(cancellationToken);
        var oldestPending = pendingCount == 0 ? null : await pending.MinAsync(message => (DateTimeOffset?)message.CreatedAt, cancellationToken);
        var parked = await db.OutboxMessages.AsNoTracking().CountAsync(message => message.PublishedAt == null && message.ParkedAt != null, cancellationToken);

        var inFlight = db.SourceSearches.IgnoreQueryFilters().AsNoTracking()
            .Where(search => search.Status == SearchStatus.Pending || search.Status == SearchStatus.Running);
        var inFlightCount = await inFlight.CountAsync(cancellationToken);
        var oldestInFlight = inFlightCount == 0 ? null : await inFlight.MinAsync(search => (DateTimeOffset?)search.CreatedAt, cancellationToken);

        var snapshot = new PipelineSnapshot(pendingCount, parked, AgeSeconds(now, oldestPending), inFlightCount, AgeSeconds(now, oldestInFlight));
        PipelineMetrics.Current = snapshot;
        return snapshot;
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var settings = options.Value;
        if (!settings.Enabled)
        {
            LogDisabled();
            return;
        }

        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(Math.Max(5, settings.SampleIntervalSeconds)), clock);
        do
        {
            try
            {
                await SampleAsync(stoppingToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                LogSampleFailed(exception);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private static double AgeSeconds(DateTimeOffset now, DateTimeOffset? since) =>
        since is null ? 0 : Math.Max(0, (now - since.Value).TotalSeconds);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The pipeline monitor is disabled (Radar:Pipeline:Enabled = false): the pipeline gauges stay at zero")]
    private partial void LogDisabled();

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not sample the pipeline; the gauges keep the previous values")]
    private partial void LogSampleFailed(Exception exception);
}
