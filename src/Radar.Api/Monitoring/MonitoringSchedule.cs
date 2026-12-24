using Radar.Api.Domain.Monitoring;

namespace Radar.Api.Monitoring;

/// <summary>
/// Computes when a client is screened next. The schedule is written in the local time of the client (time zone, time of day,
/// day of the week or of the month), so daylight saving changes do not move the run in the eyes of the user.
/// </summary>
public static class MonitoringSchedule
{
    private const int SearchDays = 800;

    /// <summary>The first run strictly after <paramref name="after"/>.</summary>
    /// <param name="frequency">How often.</param>
    /// <param name="zone">Time zone of the client.</param>
    /// <param name="timeOfDay">Local time of the run.</param>
    /// <param name="dayOfWeek">Day of the week for weekly and biweekly schedules.</param>
    /// <param name="dayOfMonth">Day of the month (1 to 31) for monthly schedules; months that are shorter run on their last day.</param>
    /// <param name="after">The instant to start looking from, exclusive.</param>
    /// <returns>The instant of the next run.</returns>
    public static DateTimeOffset Next(MonitoringFrequency frequency, TimeZoneInfo zone, TimeOnly timeOfDay, DayOfWeek dayOfWeek, int dayOfMonth, DateTimeOffset after)
    {
        ArgumentNullException.ThrowIfNull(zone);
        var firstDate = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(after, zone).Date).AddDays(-1);
        for (var offset = 0; offset < SearchDays; offset++)
        {
            var date = firstDate.AddDays(offset);
            if (!Matches(frequency, date, dayOfWeek, dayOfMonth))
            {
                continue;
            }

            var instant = ToInstant(date, timeOfDay, zone);
            if (instant > after)
            {
                return instant;
            }
        }

        throw new InvalidOperationException("No run found in the next two years.");
    }

    /// <summary>
    /// The run that follows <paramref name="dueAt"/> once it ran at <paramref name="now"/>: a client that was offline does not get one run per missed
    /// period, it gets the next one in the future. Biweekly keeps its rhythm of two weeks from the run that was due.
    /// </summary>
    /// <param name="frequency">How often.</param>
    /// <param name="zone">Time zone of the client.</param>
    /// <param name="timeOfDay">Local time of the run.</param>
    /// <param name="dayOfWeek">Day of the week for weekly and biweekly schedules.</param>
    /// <param name="dayOfMonth">Day of the month for monthly schedules.</param>
    /// <param name="dueAt">When the run that just started was due.</param>
    /// <param name="now">The current instant.</param>
    /// <returns>The instant of the next run.</returns>
    public static DateTimeOffset NextAfterRun(MonitoringFrequency frequency, TimeZoneInfo zone, TimeOnly timeOfDay, DayOfWeek dayOfWeek, int dayOfMonth, DateTimeOffset dueAt, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(zone);
        if (frequency != MonitoringFrequency.Biweekly)
        {
            return Next(frequency, zone, timeOfDay, dayOfWeek, dayOfMonth, dueAt > now ? dueAt : now);
        }

        var date = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(dueAt, zone).Date);
        DateTimeOffset next;
        do
        {
            date = date.AddDays(14);
            next = ToInstant(date, timeOfDay, zone);
        }
        while (next <= now);
        return next;
    }

    /// <summary>
    /// The windows <see cref="NextAfterRun"/> skipped: every one strictly after <paramref name="dueAt"/> and strictly before <paramref name="nextRunAt"/>,
    /// with the same zone, time of day and day rules (Biweekly keeps its two-week rhythm from <paramref name="dueAt"/>).
    /// </summary>
    /// <param name="frequency">How often.</param>
    /// <param name="zone">Time zone of the client.</param>
    /// <param name="timeOfDay">Local time of the run.</param>
    /// <param name="dayOfWeek">Day of the week for weekly and biweekly schedules.</param>
    /// <param name="dayOfMonth">Day of the month for monthly schedules.</param>
    /// <param name="dueAt">The window that was claimed.</param>
    /// <param name="nextRunAt">The next window the schedule keeps, as <see cref="NextAfterRun"/> returned it.</param>
    /// <param name="limit">Most windows to return; the earliest ones are kept.</param>
    /// <returns>The skipped windows in order.</returns>
    public static IReadOnlyList<DateTimeOffset> MissedWindows(MonitoringFrequency frequency, TimeZoneInfo zone, TimeOnly timeOfDay, DayOfWeek dayOfWeek, int dayOfMonth, DateTimeOffset dueAt, DateTimeOffset nextRunAt, int limit)
    {
        ArgumentNullException.ThrowIfNull(zone);
        var missed = new List<DateTimeOffset>();
        var current = dueAt;
        var date = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(dueAt, zone).Date);
        while (missed.Count < limit)
        {
            if (frequency == MonitoringFrequency.Biweekly)
            {
                date = date.AddDays(14);
                current = ToInstant(date, timeOfDay, zone);
            }
            else
            {
                current = Next(frequency, zone, timeOfDay, dayOfWeek, dayOfMonth, current);
            }

            if (current >= nextRunAt)
            {
                break;
            }

            missed.Add(current);
        }

        return missed;
    }

    /// <summary>Parses <c>HH:mm</c>.</summary>
    /// <param name="text">The text.</param>
    /// <param name="time">The time, if it parsed.</param>
    /// <returns>Whether it is a valid time of day.</returns>
    public static bool TryParseTime(string? text, out TimeOnly time) =>
        TimeOnly.TryParseExact(text, "HH:mm", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out time);

    private static bool Matches(MonitoringFrequency frequency, DateOnly date, DayOfWeek dayOfWeek, int dayOfMonth) => frequency switch
    {
        MonitoringFrequency.Daily => true,
        MonitoringFrequency.Weekly or MonitoringFrequency.Biweekly => date.DayOfWeek == dayOfWeek,
        MonitoringFrequency.Monthly => date.Day == Math.Min(dayOfMonth, DateTime.DaysInMonth(date.Year, date.Month)),
        _ => throw new ArgumentOutOfRangeException(nameof(frequency)),
    };

    /// <summary>A local time that does not exist (the hour skipped by the clock change) runs one hour later; one that happens twice runs the first time.</summary>
    private static DateTimeOffset ToInstant(DateOnly date, TimeOnly time, TimeZoneInfo zone)
    {
        var local = date.ToDateTime(time, DateTimeKind.Unspecified);
        if (zone.IsInvalidTime(local))
        {
            local = local.AddHours(1);
        }

        var offset = zone.IsAmbiguousTime(local) ? zone.GetAmbiguousTimeOffsets(local).Max() : zone.GetUtcOffset(local);
        return new DateTimeOffset(local, offset).ToUniversalTime();
    }
}
