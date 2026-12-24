using System.Linq.Expressions;
using FvIntegrityAi.Chassis.Pagination;
using FvIntegrityAi.Chassis.Persistence;
using Microsoft.EntityFrameworkCore;
using Radar.Api.Domain.Screening;
using Radar.Api.Infrastructure.Persistence;
using Radar.Contracts;

namespace Radar.Api.Admin;

/// <summary>
/// Reads the screenings of every application and tenant for EY: who asked, for which tenant and how it went. Unlike
/// <c>ScreeningQueries</c> it is not limited to one tenant, so it ignores the global filter and is only for administrators.
/// </summary>
public sealed class ExecutionAdministration(RadarDbContext db, PageRequestFactory pages)
{
    private static readonly SortPolicy Sorting = new(["requestedAt", "completedAt", "status"], new SortOrder("requestedAt", SortDirection.Desc));

    private static readonly Dictionary<string, Expression<Func<ScreeningRequest, object>>> SortMap = new(StringComparer.Ordinal)
    {
        ["requestedAt"] = screening => screening.RequestedAt,
        ["completedAt"] = screening => screening.CompletedAt!,
        ["status"] = screening => screening.Status,
    };

    /// <summary>The call log of one screening, by source and attempt; null if the screening does not exist.</summary>
    public async Task<IReadOnlyList<SourceCallView>?> CallsAsync(Guid screeningId, CancellationToken cancellationToken)
    {
        var exists = await db.ScreeningRequests.IgnoreQueryFilters().AsNoTracking().AnyAsync(screening => screening.Id == screeningId, cancellationToken);
        if (!exists)
        {
            return null;
        }

        return await db.SourceSearchCalls.IgnoreQueryFilters().AsNoTracking()
            .Where(call => call.ScreeningRequestId == screeningId)
            .OrderBy(call => call.SourceCode).ThenBy(call => call.Attempt)
            .Select(call => new SourceCallView(call.SourceCode, call.Attempt, call.Outcome, call.ErrorCode, call.Retryable, call.Host, call.HttpStatus, call.DurationMs, call.RetryAfterSeconds, call.BackoffMs, call.Detail, call.FaultKind, call.Phase, call.ExceptionType, call.CreatedAt))
            .ToListAsync(cancellationToken);
    }

    public async Task<Page<ExecutionView>> ListAsync(PageCriteria criteria, ExecutionFilter filter, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(criteria);
        ArgumentNullException.ThrowIfNull(filter);
        var request = pages.ToPageRequest(criteria, Sorting);

        var query = db.ScreeningRequests.IgnoreQueryFilters().AsNoTracking();
        if (!string.IsNullOrWhiteSpace(filter.Application))
        {
            var code = filter.Application.Trim();
            query = query.Where(screening => db.Applications.Any(application => application.Id == screening.ApplicationId && application.Code == code));
        }

        if (!string.IsNullOrWhiteSpace(filter.Tenant))
        {
            var code = filter.Tenant.Trim();
            query = query.Where(screening => db.Tenants.Any(tenant => tenant.Id == screening.TenantId && tenant.Code == code));
        }

        if (filter.Status is { } status)
        {
            query = query.Where(screening => screening.Status == status);
        }

        var page = await query.ToPageAsync(request, SortMap, screening => screening.Id, cancellationToken);
        var ids = page.Content.Select(screening => screening.Id).ToList();
        var applicationIds = page.Content.Select(screening => screening.ApplicationId).Distinct().ToList();
        var tenantIds = page.Content.Select(screening => screening.TenantId).Distinct().ToList();
        var applications = await db.Applications.AsNoTracking().Where(application => applicationIds.Contains(application.Id)).ToDictionaryAsync(application => application.Id, application => (application.Code, application.Name), cancellationToken);
        var tenants = await db.Tenants.AsNoTracking().Where(tenant => tenantIds.Contains(tenant.Id)).ToDictionaryAsync(tenant => tenant.Id, tenant => (tenant.Code, tenant.Name), cancellationToken);

        var subjectRows = await (
                from link in db.ScreeningSubjects.IgnoreQueryFilters().AsNoTracking()
                join subject in db.Subjects.IgnoreQueryFilters().AsNoTracking() on link.SubjectId equals subject.Id
                where ids.Contains(link.ScreeningRequestId) && link.Ordinal == 0
                select new { link.ScreeningRequestId, subject.FullName, subject.SubjectType, subject.Country })
            .ToListAsync(cancellationToken);
        var subjects = subjectRows.ToDictionary(row => row.ScreeningRequestId);

        var searchRows = await db.SourceSearches.IgnoreQueryFilters().AsNoTracking()
            .Where(search => ids.Contains(search.ScreeningRequestId))
            .Select(search => new { search.ScreeningRequestId, search.Status, search.FromCache })
            .ToListAsync(cancellationToken);
        var searches = searchRows.ToLookup(row => row.ScreeningRequestId);

        return page.Map(screening =>
        {
            applications.TryGetValue(screening.ApplicationId, out var application);
            tenants.TryGetValue(screening.TenantId, out var tenant);
            subjects.TryGetValue(screening.Id, out var subject);
            var rows = searches[screening.Id].ToList();
            return new ExecutionView(
                screening.Id,
                screening.Status,
                application.Code ?? string.Empty,
                application.Name ?? string.Empty,
                tenant.Code ?? string.Empty,
                tenant.Name ?? string.Empty,
                subject?.FullName,
                subject?.SubjectType,
                subject?.Country,
                screening.ExternalReference,
                rows.Count,
                rows.Count(row => row.Status == SearchStatus.Completed),
                rows.Count(row => row.Status is SearchStatus.Failed or SearchStatus.Expired),
                rows.Count(row => row.Status == SearchStatus.Skipped),
                rows.Count(row => row.FromCache),
                screening.RequestedAt,
                screening.CompletedAt);
        });
    }
}
