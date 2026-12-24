namespace Radar.Api.Monitoring;

/// <summary>
/// Wakes the <see cref="MonitoringScheduler"/> of this instance when a run started by hand waits to be launched in the background, so it
/// does not wait for the next round. Other instances find the run in their own next round.
/// </summary>
public sealed class MonitoringLaunchSignal
{
    private readonly Lock _gate = new();
    private TaskCompletionSource _next = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Ends the current wait of the scheduler, or the next one if it is in a round now.</summary>
    public void Notify()
    {
        lock (_gate)
        {
            _next.TrySetResult();
        }
    }

    /// <summary>Arms a wait before a round: the task ends with the first <see cref="Notify"/> after this call.</summary>
    /// <returns>A task that completes when a run started by hand waits to be launched.</returns>
    public Task NextAsync()
    {
        lock (_gate)
        {
            if (_next.Task.IsCompleted)
            {
                _next = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            }

            return _next.Task;
        }
    }
}
