using Radar.Api.Domain.Monitoring;

namespace Radar.Api.Monitoring;

/// <summary>Body of the <c>monitoring.run.completed</c> notification: the counts of the run and some of the suppliers that changed.</summary>
/// <param name="RunId">Id of the run.</param>
/// <param name="Trigger">Scheduled or Manual.</param>
/// <param name="StartedAt">When the run started.</param>
/// <param name="CompletedAt">When it ended.</param>
/// <param name="SuppliersTotal">Suppliers screened.</param>
/// <param name="SuppliersNewFindings">Suppliers that had no findings and now have some.</param>
/// <param name="SuppliersChanged">Suppliers whose findings changed.</param>
/// <param name="SuppliersUnchanged">Suppliers with the same findings.</param>
/// <param name="SuppliersBaseline">Suppliers screened for the first time.</param>
/// <param name="SuppliersFailed">Suppliers whose screening failed.</param>
/// <param name="Suppliers">The first suppliers that changed, by name; the rest are in the run.</param>
/// <param name="ScheduleId">Schedule that started the run, if any.</param>
/// <param name="ScheduleName">Name of that schedule.</param>
/// <param name="Scope">Readable scope of the run.</param>
public sealed record MonitoringRunCompletedData(
    Guid RunId,
    MonitoringTrigger Trigger,
    DateTimeOffset StartedAt,
    DateTimeOffset CompletedAt,
    int SuppliersTotal,
    int SuppliersNewFindings,
    int SuppliersChanged,
    int SuppliersUnchanged,
    int SuppliersBaseline,
    int SuppliersFailed,
    IReadOnlyList<SupplierChangeSummary> Suppliers,
    Guid? ScheduleId = null,
    string? ScheduleName = null,
    string? Scope = null);
