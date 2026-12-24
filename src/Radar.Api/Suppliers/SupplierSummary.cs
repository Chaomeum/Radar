using Microsoft.EntityFrameworkCore;
using Radar.Api.Domain.Screening;
using Radar.Api.Infrastructure.Persistence;
using Radar.Api.Screening;

namespace Radar.Api.Suppliers;

/// <summary>Copies the state of a screening into the suppliers that point to it, so the portfolio lists them without joining the results.</summary>
public static class SupplierSummary
{
    /// <summary>
    /// Updates the tracked suppliers whose latest screening is <paramref name="screeningId"/>; the caller saves. When the status is final
    /// it also computes the highest severity among the findings of the searches that completed.
    /// </summary>
    public static async Task ApplyAsync(RadarDbContext db, Guid screeningId, ScreeningStatus status, DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        var suppliers = await db.Suppliers.IgnoreQueryFilters()
            .Where(supplier => supplier.LastScreeningId == screeningId)
            .ToListAsync(cancellationToken);
        if (suppliers.Count == 0)
        {
            return;
        }

        RiskLevel? risk = null;
        int? matches = null;
        if (status is ScreeningStatus.Completed or ScreeningStatus.CompletedWithErrors)
        {
            var resultIds = await db.SourceSearches.IgnoreQueryFilters().AsNoTracking()
                .Where(search => search.ScreeningRequestId == screeningId && search.Status == SearchStatus.Completed && search.SourceResultId != null)
                .Select(search => search.SourceResultId!.Value)
                .ToListAsync(cancellationToken);
            matches = resultIds.Count == 0
                ? 0
                : await db.SourceResults.IgnoreQueryFilters().AsNoTracking()
                    .Where(result => resultIds.Contains(result.Id))
                    .SumAsync(result => result.MatchCount, cancellationToken);
            var severities = resultIds.Count == 0
                ? []
                : await db.Findings.IgnoreQueryFilters().AsNoTracking()
                    .Where(finding => resultIds.Contains(finding.SourceResultId) && finding.Severity != null)
                    .Select(finding => finding.Severity)
                    .Distinct()
                    .ToListAsync(cancellationToken);
            risk = RiskLevels.From(severities);
        }

        foreach (var supplier in suppliers)
        {
            supplier.LastScreeningStatus = status;
            supplier.LastRiskLevel = risk;
            supplier.LastMatchCount = matches;
            supplier.UpdatedAt = now;
        }
    }
}
