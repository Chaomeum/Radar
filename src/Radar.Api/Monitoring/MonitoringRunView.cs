using Radar.Api.Domain.Monitoring;

namespace Radar.Api.Monitoring;

/// <summary>A monitoring run and the summary of what it found.</summary>
/// <param name="Id">Id of the run.</param>
/// <param name="Trigger">Scheduled or Manual.</param>
/// <param name="Status">Starting, Running, Completed or Failed.</param>
/// <param name="ScheduledFor">When it was due; null for manual runs.</param>
/// <param name="StartedAt">When it started.</param>
/// <param name="CompletedAt">When every screening ended; null while it runs.</param>
/// <param name="SuppliersTotal">Suppliers screened.</param>
/// <param name="SuppliersNewFindings">Suppliers that had no findings and now have some.</param>
/// <param name="SuppliersChanged">Suppliers whose findings changed (new, resolved or more severe).</param>
/// <param name="SuppliersUnchanged">Suppliers with the same findings.</param>
/// <param name="SuppliersBaseline">Suppliers screened for the first time: there was nothing to compare with.</param>
/// <param name="SuppliersFailed">Suppliers whose screening could not be requested or did not end.</param>
/// <param name="ErrorCode">Why the run failed, if it did.</param>
/// <param name="ScheduleId">Schedule that started the run; null for a run of the whole portfolio or one older than schedules.</param>
/// <param name="ScheduleName">Name the schedule had when the run started.</param>
/// <param name="Scope">Readable scope the run reviewed, for example <c>Toda la cartera</c>.</param>
/// <param name="EmailsTotal">Emails staged for this run; 0 when none were sent (email off, nobody to tell or nothing to report).</param>
/// <param name="EmailsSent">Of them, the ones the provider accepted.</param>
/// <param name="EmailsPending">Of them, the ones still waiting or being retried.</param>
/// <param name="EmailsFailed">Of them, the ones abandoned after failing.</param>
public sealed record MonitoringRunView(
    Guid Id,
    MonitoringTrigger Trigger,
    MonitoringRunStatus Status,
    DateTimeOffset? ScheduledFor,
    DateTimeOffset StartedAt,
    DateTimeOffset? CompletedAt,
    int SuppliersTotal,
    int SuppliersNewFindings,
    int SuppliersChanged,
    int SuppliersUnchanged,
    int SuppliersBaseline,
    int SuppliersFailed,
    string? ErrorCode,
    int EmailsTotal = 0,
    int EmailsSent = 0,
    int EmailsPending = 0,
    int EmailsFailed = 0,
    Guid? ScheduleId = null,
    string? ScheduleName = null,
    string? Scope = null);
