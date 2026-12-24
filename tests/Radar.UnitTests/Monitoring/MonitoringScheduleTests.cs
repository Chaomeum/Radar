using Radar.Api.Domain.Monitoring;
using Radar.Api.Monitoring;

namespace Radar.UnitTests.Monitoring;

public sealed class MonitoringScheduleTests
{
    private static readonly TimeZoneInfo Utc = TimeZoneInfo.Utc;
    private static readonly TimeOnly Nine = new(9, 0);

    private static DateTimeOffset At(int year, int month, int day, int hour = 0, int minute = 0) => new(year, month, day, hour, minute, 0, TimeSpan.Zero);

    [Fact]
    public void daily_runs_today_when_the_time_has_not_passed_and_tomorrow_otherwise()
    {
        Assert.Equal(At(2026, 12, 5, 9), MonitoringSchedule.Next(MonitoringFrequency.Daily, Utc, Nine, DayOfWeek.Monday, 1, At(2026, 12, 5, 8)));
        Assert.Equal(At(2026, 12, 6, 9), MonitoringSchedule.Next(MonitoringFrequency.Daily, Utc, Nine, DayOfWeek.Monday, 1, At(2026, 12, 5, 9)));
    }

    [Fact]
    public void weekly_runs_on_the_configured_weekday()
    {
        var saturday = At(2026, 12, 5, 12);

        var next = MonitoringSchedule.Next(MonitoringFrequency.Weekly, Utc, Nine, DayOfWeek.Monday, 1, saturday);

        Assert.Equal(At(2026, 12, 7, 9), next);
        Assert.Equal(DayOfWeek.Monday, next.DayOfWeek);
    }

    [Theory]
    [InlineData(2026, 1, 31, 2026, 2, 28)]
    [InlineData(2028, 1, 31, 2028, 2, 29)]
    [InlineData(2026, 3, 31, 2026, 4, 30)]
    [InlineData(2026, 12, 31, 2027, 1, 31)]
    public void monthly_on_the_31st_runs_on_the_last_day_of_shorter_months(int year, int month, int day, int nextYear, int nextMonth, int nextDay)
    {
        var next = MonitoringSchedule.Next(MonitoringFrequency.Monthly, Utc, Nine, DayOfWeek.Monday, 31, At(year, month, day, 10));

        Assert.Equal(At(nextYear, nextMonth, nextDay, 9), next);
    }

    [Fact]
    public void the_time_of_day_is_read_in_the_zone_of_the_client()
    {
        var lima = TimeZoneInfo.FindSystemTimeZoneById("America/Lima");

        var next = MonitoringSchedule.Next(MonitoringFrequency.Daily, lima, Nine, DayOfWeek.Monday, 1, At(2026, 12, 5, 0));

        Assert.Equal(At(2026, 12, 5, 14), next);
    }

    [Fact]
    public void daylight_saving_keeps_the_local_time()
    {
        var newYork = TimeZoneInfo.FindSystemTimeZoneById("America/New_York");

        var winter = MonitoringSchedule.Next(MonitoringFrequency.Daily, newYork, Nine, DayOfWeek.Monday, 1, At(2026, 3, 7, 10));
        var summer = MonitoringSchedule.Next(MonitoringFrequency.Daily, newYork, Nine, DayOfWeek.Monday, 1, At(2026, 3, 8, 15));

        Assert.Equal(At(2026, 3, 7, 14), winter);
        Assert.Equal(At(2026, 3, 9, 13), summer);
    }

    [Fact]
    public void a_local_time_skipped_by_the_clock_change_runs_one_hour_later()
    {
        var newYork = TimeZoneInfo.FindSystemTimeZoneById("America/New_York");

        var next = MonitoringSchedule.Next(MonitoringFrequency.Daily, newYork, new TimeOnly(2, 30), DayOfWeek.Monday, 1, At(2026, 3, 8, 0));

        Assert.Equal(At(2026, 3, 8, 7, 30), next);
    }

    [Fact]
    public void biweekly_keeps_its_rhythm_from_the_run_that_was_due()
    {
        var due = At(2026, 12, 7, 9);

        var next = MonitoringSchedule.NextAfterRun(MonitoringFrequency.Biweekly, Utc, Nine, DayOfWeek.Monday, 1, due, due.AddMinutes(3));

        Assert.Equal(At(2026, 12, 21, 9), next);
    }

    [Fact]
    public void a_client_that_was_offline_skips_the_missed_runs()
    {
        var due = At(2026, 12, 7, 9);

        var biweekly = MonitoringSchedule.NextAfterRun(MonitoringFrequency.Biweekly, Utc, Nine, DayOfWeek.Monday, 1, due, At(2027, 1, 20));
        var daily = MonitoringSchedule.NextAfterRun(MonitoringFrequency.Daily, Utc, Nine, DayOfWeek.Monday, 1, due, At(2026, 12, 20, 10));

        Assert.Equal(At(2027, 2, 1, 9), biweekly);
        Assert.Equal(At(2026, 12, 21, 9), daily);
    }

    [Fact]
    public void a_daily_schedule_that_ran_late_reports_the_days_it_skipped()
    {
        var due = At(2026, 12, 7, 9);
        var now = At(2026, 12, 10, 10);
        var next = MonitoringSchedule.NextAfterRun(MonitoringFrequency.Daily, Utc, Nine, DayOfWeek.Monday, 1, due, now);

        var missed = MonitoringSchedule.MissedWindows(MonitoringFrequency.Daily, Utc, Nine, DayOfWeek.Monday, 1, due, next, 400);

        Assert.Equal([At(2026, 12, 8, 9), At(2026, 12, 9, 9), At(2026, 12, 10, 9)], missed);
    }

    [Fact]
    public void a_weekly_schedule_reports_the_weeks_it_skipped()
    {
        var due = At(2026, 12, 7, 9);
        var next = MonitoringSchedule.NextAfterRun(MonitoringFrequency.Weekly, Utc, Nine, DayOfWeek.Monday, 1, due, At(2026, 12, 30));

        var missed = MonitoringSchedule.MissedWindows(MonitoringFrequency.Weekly, Utc, Nine, DayOfWeek.Monday, 1, due, next, 400);

        Assert.Equal([At(2026, 12, 14, 9), At(2026, 12, 21, 9), At(2026, 12, 28, 9)], missed);
    }

    [Fact]
    public void a_biweekly_schedule_keeps_its_rhythm_from_the_run_that_was_due()
    {
        var due = At(2026, 12, 7, 9);
        var next = MonitoringSchedule.NextAfterRun(MonitoringFrequency.Biweekly, Utc, Nine, DayOfWeek.Monday, 1, due, At(2027, 1, 20));

        var missed = MonitoringSchedule.MissedWindows(MonitoringFrequency.Biweekly, Utc, Nine, DayOfWeek.Monday, 1, due, next, 400);

        Assert.Equal([At(2026, 12, 21, 9), At(2027, 1, 4, 9), At(2027, 1, 18, 9)], missed);
    }

    [Fact]
    public void a_monthly_schedule_reports_the_months_it_skipped_including_short_months()
    {
        var due = At(2026, 10, 31, 9);
        var next = MonitoringSchedule.NextAfterRun(MonitoringFrequency.Monthly, Utc, Nine, DayOfWeek.Monday, 31, due, At(2027, 3, 1));

        var missed = MonitoringSchedule.MissedWindows(MonitoringFrequency.Monthly, Utc, Nine, DayOfWeek.Monday, 31, due, next, 400);

        Assert.Equal([At(2026, 11, 30, 9), At(2026, 12, 31, 9), At(2027, 1, 31, 9), At(2027, 2, 28, 9)], missed);
    }

    [Fact]
    public void missed_windows_follow_the_local_time_across_a_clock_change()
    {
        var newYork = TimeZoneInfo.FindSystemTimeZoneById("America/New_York");
        var due = At(2026, 3, 6, 14);
        var next = MonitoringSchedule.NextAfterRun(MonitoringFrequency.Daily, newYork, Nine, DayOfWeek.Monday, 1, due, At(2026, 3, 9, 14));

        var missed = MonitoringSchedule.MissedWindows(MonitoringFrequency.Daily, newYork, Nine, DayOfWeek.Monday, 1, due, next, 400);

        Assert.Equal([At(2026, 3, 7, 14), At(2026, 3, 8, 13), At(2026, 3, 9, 13)], missed);
    }

    [Theory]
    [InlineData(MonitoringFrequency.Daily)]
    [InlineData(MonitoringFrequency.Biweekly)]
    public void a_run_on_time_skips_nothing(MonitoringFrequency frequency)
    {
        var due = At(2026, 12, 7, 9);
        var next = MonitoringSchedule.NextAfterRun(frequency, Utc, Nine, DayOfWeek.Monday, 1, due, due.AddMinutes(3));

        Assert.Empty(MonitoringSchedule.MissedWindows(frequency, Utc, Nine, DayOfWeek.Monday, 1, due, next, 400));
    }

    [Fact]
    public void missed_windows_are_capped_to_the_earliest_ones()
    {
        var due = At(2026, 12, 7, 9);
        var next = MonitoringSchedule.NextAfterRun(MonitoringFrequency.Daily, Utc, Nine, DayOfWeek.Monday, 1, due, At(2027, 12, 7, 10));

        var missed = MonitoringSchedule.MissedWindows(MonitoringFrequency.Daily, Utc, Nine, DayOfWeek.Monday, 1, due, next, 5);

        Assert.Equal([At(2026, 12, 8, 9), At(2026, 12, 9, 9), At(2026, 12, 10, 9), At(2026, 12, 11, 9), At(2026, 12, 12, 9)], missed);
    }

    [Theory]
    [InlineData("09:00", true)]
    [InlineData("23:59", true)]
    [InlineData("24:00", false)]
    [InlineData("9am", false)]
    [InlineData(null, false)]
    public void parses_the_time_of_day(string? text, bool valid) => Assert.Equal(valid, MonitoringSchedule.TryParseTime(text, out _));
}
