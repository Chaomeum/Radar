using Microsoft.EntityFrameworkCore;
using Radar.Api.Domain.Screening;
using Radar.Api.Infrastructure.Persistence;
using Radar.Api.Notifications;
using Radar.Contracts;

namespace Radar.Api.Screening;

/// <summary>
/// Closes a screening when its last search ends and, when the application that created it has a webhook, queues the
/// notification in the same transaction. The caller holds the lock of the screening (<see cref="ScreeningLocks"/>),
/// has already saved the change of its search and saves (and commits) after this call.
/// </summary>
public static class ScreeningCompletion
{
    /// <summary>Whether the screening was completed now: false while a search is pending or running, or when it already was.</summary>
    public static async Task<bool> TryCompleteAsync(RadarDbContext db, ScreeningRequest screening, DateTimeOffset now, CancellationToken cancellationToken, string? publicBaseUrl = null)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(screening);
        if (screening.Status is ScreeningStatus.Completed or ScreeningStatus.CompletedWithErrors)
        {
            return false;
        }

        var searches = await db.SourceSearches.IgnoreQueryFilters().AsNoTracking()
            .Where(search => search.ScreeningRequestId == screening.Id)
            .Select(search => new { search.Status, search.SourceResultId, search.ErrorCode })
            .ToListAsync(cancellationToken);
        if (searches.Any(search => search.Status is SearchStatus.Pending or SearchStatus.Running))
        {
            return false;
        }

        screening.Status = FinalStatus(searches.Select(search => search.Status));
        screening.CompletedAt = now;
        await Suppliers.SupplierSummary.ApplyAsync(db, screening.Id, screening.Status, now, cancellationToken);

        var application = await db.Applications.AsNoTracking()
            .SingleOrDefaultAsync(app => app.Id == screening.ApplicationId, cancellationToken);
        if (application is not { IsActive: true } || string.IsNullOrWhiteSpace(application.WebhookUrl))
        {
            return true;
        }

        var resultIds = searches
            .Where(search => search.Status == SearchStatus.Completed && search.SourceResultId is not null)
            .Select(search => search.SourceResultId!.Value)
            .ToList();
        var withMatches = resultIds.Count == 0
            ? 0
            : await db.SourceResults.IgnoreQueryFilters()
                .CountAsync(result => resultIds.Contains(result.Id) && result.HasMatches, cancellationToken);
        IReadOnlyList<string?> severities = resultIds.Count == 0
            ? []
            : await db.Findings.IgnoreQueryFilters()
                .Where(finding => resultIds.Contains(finding.SourceResultId) && finding.Severity != null)
                .Select(finding => finding.Severity)
                .Distinct()
                .ToListAsync(cancellationToken);

        var summary = new ScreeningSummary(
            searches.Count,
            searches.Count(search => search.Status == SearchStatus.Completed),
            searches.Count(search => search.Status == SearchStatus.Failed && search.ErrorCode != SearchErrorCodes.Cancelled),
            searches.Count(search => search.ErrorCode == SearchErrorCodes.Cancelled),
            searches.Count(search => search.Status == SearchStatus.Skipped),
            searches.Count(search => search.Status == SearchStatus.Expired),
            withMatches,
            RiskLevels.From(severities),
            NotApplicableSource.FromJson(screening.NotApplicableJson)?.Count);

        var tenantCode = await db.Tenants.AsNoTracking()
            .Where(tenant => tenant.Id == screening.TenantId)
            .Select(tenant => tenant.Code)
            .SingleAsync(cancellationToken);

        var deliveryId = Guid.CreateVersion7();
        var eventType = WebhookEvents.TypeFor(searches.Select(search => search.ErrorCode));
        var webhookEvent = new WebhookEvent(
            WebhookEvents.CurrentVersion,
            deliveryId,
            eventType,
            now,
            tenantCode,
            new ScreeningCompletedData(screening.Id, screening.ExternalReference, screening.Status, summary, ScreeningPaths.Links(screening.Id, publicBaseUrl)));

        db.WebhookDeliveries.Add(new WebhookDelivery
        {
            Id = deliveryId,
            TenantId = screening.TenantId,
            ApplicationId = application.Id,
            ScreeningRequestId = screening.Id,
            EventType = eventType,
            Payload = WebhookEvents.Serialize(webhookEvent),
            Status = WebhookStatus.Pending,
            NextAttemptAt = now,
            CreatedAt = now,
        });

        return true;
    }

    /// <summary>The final state once every search ended: with errors when one failed or expired, since its source was not consulted.</summary>
    public static ScreeningStatus FinalStatus(IEnumerable<SearchStatus> searches) =>
        searches.Any(status => status is SearchStatus.Failed or SearchStatus.Expired)
            ? ScreeningStatus.CompletedWithErrors
            : ScreeningStatus.Completed;
}
