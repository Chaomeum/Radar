using System.Linq.Expressions;
using System.Text.Json;
using FvIntegrityAi.Chassis.Errors;
using FvIntegrityAi.Chassis.Pagination;
using FvIntegrityAi.Chassis.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Radar.Api.Domain.Screening;
using Radar.Api.Infrastructure.Persistence;
using Radar.Api.Tenancy;
using Radar.Contracts;

namespace Radar.Api.Screening;

/// <summary>
/// Reads the screenings of the current tenant. The global filter of <see cref="RadarDbContext"/> hides those of the other
/// tenants, so the id of a screening of another tenant answers as not found.
/// </summary>
public sealed class ScreeningQueries(RadarDbContext db, RequestContext context, PageRequestFactory pages, IOptions<MaintenanceOptions> maintenance, TimeProvider clock)
{
    private static readonly SortPolicy Sorting = new(["requestedAt", "completedAt", "status"], new SortOrder("requestedAt", SortDirection.Desc));

    private static readonly Dictionary<string, Expression<Func<ScreeningRequest, object>>> SortMap = new(StringComparer.Ordinal)
    {
        ["requestedAt"] = screening => screening.RequestedAt,
        ["completedAt"] = screening => screening.CompletedAt!,
        ["status"] = screening => screening.Status,
    };

    public async Task<Page<ScreeningListItem>> ListAsync(PageCriteria criteria, ScreeningFilter filter, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(criteria);
        ArgumentNullException.ThrowIfNull(filter);
        var request = pages.ToPageRequest(criteria, Sorting);

        var query = db.ScreeningRequests.AsNoTracking().VisibleTo(context);
        if (!string.IsNullOrWhiteSpace(filter.ExternalReference))
        {
            var reference = filter.ExternalReference.Trim();
            query = query.Where(screening => screening.ExternalReference == reference);
        }

        if (filter.Status is { } status)
        {
            query = query.Where(screening => screening.Status == status);
        }

        var subjectText = string.IsNullOrWhiteSpace(filter.SubjectName) ? null : filter.SubjectName.Trim();
        var subjectType = filter.SubjectType;
        if (subjectText is not null || subjectType is not null)
        {
            query = query.Where(screening => db.ScreeningSubjects.Any(link =>
                link.ScreeningRequestId == screening.Id
                && link.Ordinal == 0
                && db.Subjects.Any(subject =>
                    subject.Id == link.SubjectId
                    && (subjectText == null || subject.FullName.Contains(subjectText))
                    && (subjectType == null || subject.SubjectType == subjectType))));
        }

        if (!string.IsNullOrWhiteSpace(filter.RequestedBy))
        {
            var by = filter.RequestedBy.Trim();
            query = query.Where(screening => screening.RequestedBy != null && screening.RequestedBy.Contains(by));
        }

        if (filter.RequestedFrom is { } from)
        {
            query = query.Where(screening => screening.RequestedAt >= from);
        }

        if (filter.RequestedTo is { } to)
        {
            query = query.Where(screening => screening.RequestedAt < to);
        }

        if (filter.Origin is { } origin)
        {
            query = query.Where(screening => screening.Origin == origin);
        }

        var page = await query.ToPageAsync(request, SortMap, screening => screening.Id, cancellationToken);

        var ids = page.Content.Select(screening => screening.Id).ToList();
        var subjects = new Dictionary<Guid, (string Name, SubjectType Type, string? DocumentType, string? TaxId)>();
        if (ids.Count > 0)
        {
            var rows = await (
                    from link in db.ScreeningSubjects.AsNoTracking()
                    join subject in db.Subjects.AsNoTracking() on link.SubjectId equals subject.Id
                    where ids.Contains(link.ScreeningRequestId) && link.Ordinal == 0
                    select new { link.ScreeningRequestId, subject.FullName, subject.SubjectType, subject.TaxIdType, subject.TaxId })
                .ToListAsync(cancellationToken);
            foreach (var row in rows)
            {
                subjects[row.ScreeningRequestId] = (row.FullName, row.SubjectType, row.TaxIdType, row.TaxId);
            }
        }

        return page.Map(screening =>
        {
            var found = subjects.TryGetValue(screening.Id, out var subject);
            return new ScreeningListItem(
                screening.Id,
                screening.Status,
                screening.ExternalReference,
                found ? subject.Name : null,
                found ? subject.Type : null,
                screening.RequestedAt,
                screening.CompletedAt,
                screening.RequestedBy,
                screening.Origin,
                found ? subject.DocumentType : null,
                found ? subject.TaxId : null);
        });
    }

    public async Task<ScreeningResponse> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var screening = await LoadAsync(id, cancellationToken);
        var application = await db.Applications.AsNoTracking()
            .Where(app => app.Id == screening.ApplicationId)
            .Select(app => app.Code)
            .SingleAsync(cancellationToken);

        var subject = MainSubject(screening);
        var outboxes = await LoadOutboxAsync(screening, cancellationToken);
        var now = clock.GetUtcNow();
        return new ScreeningResponse(
            screening.Id,
            screening.Status,
            screening.ExternalReference,
            context.RequiredTenantCode,
            application,
            screening.RequestedAt,
            screening.CompletedAt,
            new SubjectView(subject.Id, subject.SubjectType, subject.FullName, subject.Country, subject.TaxId, subject.TaxIdType),
            [.. screening.Searches.OrderBy(search => search.Source!.Code, StringComparer.Ordinal).Select(search => SearchTrace.ToView(search, outboxes.GetValueOrDefault(search.Id), maintenance.Value, now))],
            ScreeningPaths.Links(screening.Id),
            screening.RequestedBy,
            screening.Origin,
            screening.SelectedCount,
            NotApplicableSource.FromJson(screening.NotApplicableJson),
            screening.SearchScope);
    }

    public async Task<ScreeningResultsResponse> GetResultsAsync(Guid id, CancellationToken cancellationToken)
    {
        var screening = await LoadAsync(id, cancellationToken);

        var resultIds = screening.Searches
            .Where(search => search.Status == SearchStatus.Completed && search.SourceResultId is not null)
            .Select(search => search.SourceResultId!.Value)
            .Distinct()
            .ToList();
        var results = new Dictionary<Guid, SourceResult>();
        if (resultIds.Count > 0)
        {
            var stored = await db.SourceResults.AsNoTracking()
                .Include(result => result.Findings)
                .Include(result => result.Evidences)
                .AsSplitQuery()
                .Where(result => resultIds.Contains(result.Id))
                .ToListAsync(cancellationToken);
            foreach (var result in stored)
            {
                results[result.Id] = result;
            }
        }

        var subjects = new List<SubjectResultsView>();
        foreach (var link in screening.Subjects.OrderBy(link => link.Ordinal))
        {
            var subject = link.Subject ?? throw new InvalidOperationException($"The screening {screening.Id} lost its subject {link.SubjectId}.");
            var sources = screening.Searches
                .Where(search => search.ScreeningSubjectId == link.Id)
                .OrderBy(search => search.Source!.Code, StringComparer.Ordinal)
                .Select(search => ToSourceResultView(search, results))
                .ToList();
            var severities = sources
                .Where(source => source.Result is not null)
                .SelectMany(source => source.Result!.Findings)
                .Select(finding => finding.Severity);

            subjects.Add(new SubjectResultsView(
                subject.Id,
                link.Role,
                subject.SubjectType,
                subject.FullName,
                subject.Country,
                subject.TaxId,
                RiskLevels.From(severities),
                sources,
                subject.TaxIdType));
        }

        return new ScreeningResultsResponse(screening.Id, screening.Status, screening.ExternalReference, screening.RequestedAt, screening.CompletedAt, subjects,
            screening.SelectedCount, NotApplicableSource.FromJson(screening.NotApplicableJson), screening.SearchScope)
        {
            PolicyKey = screening.PolicyKey,
        };
    }

    private async Task<ScreeningRequest> LoadAsync(Guid id, CancellationToken cancellationToken) =>
        await db.ScreeningRequests.AsNoTracking().VisibleTo(context)
            .Include(screening => screening.Subjects).ThenInclude(link => link.Subject)
            .Include(screening => screening.Searches).ThenInclude(search => search.Source)
            .AsSplitQuery()
            .SingleOrDefaultAsync(screening => screening.Id == id, cancellationToken)
        ?? throw new DomainException(RadarErrors.ScreeningNotFound, $"Screening {id} does not exist for this tenant.");

    private static Subject MainSubject(ScreeningRequest screening) =>
        screening.Subjects.OrderBy(link => link.Ordinal).FirstOrDefault()?.Subject
        ?? throw new InvalidOperationException($"The screening {screening.Id} has no subject.");

    private async Task<Dictionary<Guid, OutboxMessage>> LoadOutboxAsync(ScreeningRequest screening, CancellationToken cancellationToken)
    {
        var ids = screening.Searches.Select(search => search.Id).ToList();
        var messages = await db.OutboxMessages.AsNoTracking()
            .Where(message => message.SourceSearchId != null && ids.Contains(message.SourceSearchId.Value))
            .ToListAsync(cancellationToken);
        return messages
            .GroupBy(message => message.SourceSearchId!.Value)
            .ToDictionary(group => group.Key, group => group.OrderByDescending(message => message.CreatedAt).First());
    }

    private static SourceResultView ToSourceResultView(SourceSearch search, Dictionary<Guid, SourceResult> results)
    {
        var source = search.Source!;
        ResultView? view = null;
        if (search.Status == SearchStatus.Completed && search.SourceResultId is { } resultId && results.TryGetValue(resultId, out var result))
        {
            view = ToResultView(result, source.Code);
        }

        return new SourceResultView(source.Code, source.Name, source.Category, search.Status, search.FromCache, search.ErrorCode, search.ErrorMessage, view);
    }

    private static ResultView ToResultView(SourceResult result, string sourceCode)
    {
        using var payload = JsonDocument.Parse(result.Payload);
        return new ResultView(
            result.Id,
            result.HasMatches,
            result.MatchCount,
            result.Summary,
            result.RetrievedAt,
            result.ExpiresAt,
            result.PayloadSchemaVersion,
            payload.RootElement.Clone(),
            [
                .. result.Findings.OrderBy(finding => finding.Ordinal).Select(finding => new FindingView(
                    finding.Id,
                    finding.FindingType,
                    finding.RiskCategory,
                    finding.Severity,
                    finding.Criterion,
                    finding.Involvement,
                    finding.ClassifierVersion,
                    finding.Relevance,
                    finding.MatchedName,
                    finding.MatchedDocument,
                    finding.Score,
                    finding.Description,
                    finding.EventDate,
                    finding.Amount,
                    finding.Url).ForSource(sourceCode)),
            ],
            [
                .. result.Evidences.OrderBy(evidence => evidence.Ordinal).Select(evidence => new EvidenceView(
                    evidence.Id,
                    evidence.Kind,
                    evidence.SourceUrl,
                    evidence.ContentHash,
                    evidence.CreatedAt,
                    ScreeningPaths.EvidenceContent(evidence.Id))),
            ],
            result.IsPartial);
    }
}
