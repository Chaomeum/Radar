using System.Globalization;
using System.Text.Json;
using Radar.Api.Domain.Monitoring;
using Radar.Api.Infrastructure.Excel;
using Radar.Api.Infrastructure.Persistence;
using Radar.Api.Monitoring;
using Radar.Api.Notifications;
using Radar.Api.Reports;

namespace Radar.Api.Email;

/// <summary>The Excel attached to the monitoring email: one row per detected change, and nothing else.</summary>
public static class MonitoringChangesWorkbook
{
    /// <summary>Header of the sheet, in Spanish.</summary>
    public static readonly IReadOnlyList<string> Headers =
    [
        "Tercero", "Tipo de documento", "N\u00FAmero de documento", "Fuente", "Tipo de cambio", "Nivel de riesgo anterior", "Nivel de riesgo nuevo", "Nuevos hallazgos", "Detalle",
    ];

    /// <summary>Builds the file.</summary>
    /// <param name="changes">The changes of the run (only new findings or changed).</param>
    /// <param name="documents">Declared document type and number by supplier id.</param>
    /// <param name="maxRows">Rows kept; the rest are left out.</param>
    /// <returns>The bytes and the number of rows written.</returns>
    public static (byte[] Content, int Rows) Build(IEnumerable<SupplierChange> changes, IReadOnlyDictionary<Guid, (string? Type, string? Number)> documents, int maxRows)
    {
        ArgumentNullException.ThrowIfNull(changes);
        ArgumentNullException.ThrowIfNull(documents);
        var rows = changes.SelectMany(change => Rows(change, documents.GetValueOrDefault(change.SupplierId))).Take(Math.Max(1, maxRows)).ToList();
        return (TabularWorkbook.Build("cambios", Headers, rows), rows.Count);
    }

    private static IEnumerable<IReadOnlyList<string>> Rows(SupplierChange change, (string? Type, string? Number) document)
    {
        var previous = change.PreviousRiskLevel is { } before ? ReportLabels.Risk(before) : "\u2014";
        var now = change.RiskLevel is { } after ? ReportLabels.Risk(after) : "\u2014";
        var details = ParseDetails(change.Details);
        if (details.Count == 0)
        {
            yield return [change.SupplierName, ReportLabels.Dash(document.Type), ReportLabels.Dash(document.Number), "\u2014", Kind(change.ChangeKind), previous, now, change.NewCount.ToString(CultureInfo.InvariantCulture), "\u2014"];
            yield break;
        }

        foreach (var detail in details)
        {
            var text = detail.Name is { Length: > 0 } name ? $"{detail.Type}: {name}" : detail.Type;
            yield return [change.SupplierName, ReportLabels.Dash(document.Type), ReportLabels.Dash(document.Number), detail.Source, Kind(detail.Change), previous, now, detail.Change == FindingChangeKind.New ? "1" : "0", text];
        }
    }

    private static List<FindingChange> ParseDetails(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return [];
        }

        try
        {
            return JsonSerializer.Deserialize<List<FindingChange>>(json, WebhookEvents.Options) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private static string Kind(SupplierChangeKind kind) => kind == SupplierChangeKind.NewFindings ? "Primeras coincidencias" : "Cambio en los hallazgos";

    private static string Kind(FindingChangeKind kind) => kind switch
    {
        FindingChangeKind.New => "Nueva coincidencia",
        FindingChangeKind.Resolved => "Coincidencia resuelta",
        _ => "Mayor severidad",
    };
}
