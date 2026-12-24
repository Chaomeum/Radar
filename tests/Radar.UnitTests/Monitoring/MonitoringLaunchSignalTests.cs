using Radar.Api.Monitoring;

namespace Radar.UnitTests.Monitoring;

/// <summary>The wake-up of the monitoring scheduler when a run started by hand waits to be launched.</summary>
public sealed class MonitoringLaunchSignalTests
{
    [Fact]
    public void a_run_claimed_during_a_round_ends_the_wait_armed_before_it()
    {
        var signal = new MonitoringLaunchSignal();
        var wait = signal.NextAsync();
        Assert.False(wait.IsCompleted);

        signal.Notify();

        Assert.True(wait.IsCompleted);
    }

    [Fact]
    public void the_next_wait_lasts_until_another_run_is_claimed()
    {
        var signal = new MonitoringLaunchSignal();
        _ = signal.NextAsync();
        signal.Notify();

        var next = signal.NextAsync();
        Assert.False(next.IsCompleted);
        signal.Notify();

        Assert.True(next.IsCompleted);
    }
}
