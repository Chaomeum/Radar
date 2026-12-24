using System.Globalization;

namespace Radar.Api.Monitoring;

/// <summary>
/// The identity of a run inside its client: a scheduled run is named by the instant it was due, so two instances that tick at the same time
/// (or a retry) derive the same window and the unique index of the table lets only one create the run.
/// </summary>
public static class MonitoringWindow
{
    /// <summary>The window of a scheduled run.</summary>
    /// <param name="scheduledFor">When the run was due.</param>
    /// <param name="scheduleId">Schedule that is due: two schedules due at the same minute get different windows.</param>
    /// <returns>The key, for example <c>s202612051400-1a2b3c4d</c>, or <c>s202612051400</c> without schedule.</returns>
    public static string Scheduled(DateTimeOffset scheduledFor, Guid? scheduleId = null) =>
        "s" + scheduledFor.ToUniversalTime().ToString("yyyyMMddHHmm", CultureInfo.InvariantCulture)
        + (scheduleId is { } id ? "-" + id.ToString("N", CultureInfo.InvariantCulture)[^8..] : string.Empty);

    /// <summary>The window of a manual run: unique per request.</summary>
    /// <param name="runId">Id of the run.</param>
    /// <returns>The key.</returns>
    public static string Manual(Guid runId) => "m" + runId.ToString("N", CultureInfo.InvariantCulture)[..20];

    /// <summary>
    /// The <c>Idempotency-Key</c> of the screenings of the run (the id of each supplier is appended, so it must stay short): retrying the
    /// creation of a run returns the screenings it already created.
    /// </summary>
    /// <param name="windowKey">Window of the run.</param>
    /// <returns>The key.</returns>
    public static string IdempotencyKey(string windowKey) => "mon-" + windowKey;
}
