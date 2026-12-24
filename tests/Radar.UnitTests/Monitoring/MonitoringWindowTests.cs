using Radar.Api.Monitoring;

namespace Radar.UnitTests.Monitoring;

public sealed class MonitoringWindowTests
{
    [Fact]
    public void two_ticks_of_the_same_due_time_derive_the_same_window()
    {
        var due = new DateTimeOffset(2026, 12, 7, 9, 0, 0, TimeSpan.Zero);

        Assert.Equal(MonitoringWindow.Scheduled(due), MonitoringWindow.Scheduled(due.ToOffset(TimeSpan.FromHours(-5))));
        Assert.Equal("s202612070900", MonitoringWindow.Scheduled(due));
        Assert.NotEqual(MonitoringWindow.Scheduled(due), MonitoringWindow.Scheduled(due.AddDays(1)));
    }

    [Fact]
    public void two_schedules_due_at_the_same_minute_get_different_windows()
    {
        var due = new DateTimeOffset(2026, 12, 7, 9, 0, 0, TimeSpan.Zero);
        var first = MonitoringWindow.Scheduled(due, Guid.NewGuid());

        Assert.NotEqual(first, MonitoringWindow.Scheduled(due, Guid.NewGuid()));
        Assert.StartsWith("s202612070900-", first, StringComparison.Ordinal);
        Assert.True(MonitoringWindow.IdempotencyKey(first).Length + 1 + 32 <= 60);
    }

    [Fact]
    public void the_idempotency_key_leaves_room_for_the_supplier_id()
    {
        var longest = MonitoringWindow.IdempotencyKey(MonitoringWindow.Manual(Guid.NewGuid()));

        Assert.True(longest.Length + 1 + 32 <= 60);
        Assert.NotEqual(MonitoringWindow.Manual(Guid.NewGuid()), MonitoringWindow.Manual(Guid.NewGuid()));
    }
}
