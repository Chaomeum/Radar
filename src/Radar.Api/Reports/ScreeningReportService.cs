using FvIntegrityAi.Chassis.Errors;
using Microsoft.EntityFrameworkCore;
using Radar.Api.Domain.Screening;
using Radar.Api.Infrastructure.Persistence;
using Radar.Api.Screening;
using Radar.Contracts;

namespace Radar.Api.Reports;

/// <summary>Produces the PDF report of a completed screening of the current tenant.</summary>
public sealed class ScreeningReportService(ScreeningQueries queries, RadarDbContext db, TimeProvider clock)
{
    /// <summary>The PDF of the screening; 404 if it is not the tenant's, 409 while it has not finished.</summary>
    public async Task<byte[]> CreatePdfAsync(Guid id, CancellationToken cancellationToken)
    {
        var screening = await queries.GetAsync(id, cancellationToken);
        if (screening.Status is not (ScreeningStatus.Completed or ScreeningStatus.CompletedWithErrors))
        {
            throw new DomainException(RadarErrors.ScreeningNotCompleted, $"Screening {id} has not finished: the report is available when it does.");
        }

        var results = await queries.GetResultsAsync(id, cancellationToken);
        ScreeningResultsResponse? previous = null;
        if (screening.Origin == ScreeningOrigin.Automatic && screening.ExternalReference is { } reference)
        {
            var previousId = await db.ScreeningRequests.AsNoTracking()
                .Where(other => other.ExternalReference == reference && other.Id != id && other.RequestedAt < screening.RequestedAt
                    && (other.Status == ScreeningStatus.Completed || other.Status == ScreeningStatus.CompletedWithErrors))
                .OrderByDescending(other => other.RequestedAt)
                .Select(other => (Guid?)other.Id)
                .FirstOrDefaultAsync(cancellationToken);
            if (previousId is { } found)
            {
                previous = await queries.GetResultsAsync(found, cancellationToken);
            }
        }

        var model = ScreeningReportBuilder.Build(screening, results, previous, clock.GetUtcNow());
        return ScreeningReportRenderer.Render(model);
    }
}
