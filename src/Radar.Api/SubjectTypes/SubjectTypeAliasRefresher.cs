using Radar.Api.Infrastructure.Persistence;

namespace Radar.Api.SubjectTypes;

/// <summary>Loads the aliases at startup and every minute, so that several API instances converge; a failed refresh keeps the previous snapshot.</summary>
public sealed partial class SubjectTypeAliasRefresher(
    SubjectTypeAliasSnapshot snapshot,
    IServiceScopeFactory scopes,
    TimeProvider clock,
    ILogger<SubjectTypeAliasRefresher> logger) : BackgroundService
{
    /// <summary>How often every instance reloads the list, whoever wrote it.</summary>
    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(60);

    /// <summary>Loads the aliases once; a failure is logged and the previous snapshot stays.</summary>
    /// <param name="cancellationToken">Cancels the query.</param>
    /// <returns>Whether the snapshot was replaced.</returns>
    public async Task<bool> RefreshAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            await snapshot.RefreshAsync(scope.ServiceProvider.GetRequiredService<RadarDbContext>(), cancellationToken);
            return true;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogRefreshFailed(exception);
            return false;
        }
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval, clock);
        do
        {
            await RefreshAsync(stoppingToken);
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The subject type aliases could not be refreshed; the previous list stays in use")]
    private partial void LogRefreshFailed(Exception exception);
}
