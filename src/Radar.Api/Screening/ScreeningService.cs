using System.Text.Json;
using FvIntegrityAi.Chassis.Errors;
using FvIntegrityAi.Chassis.Messaging.Kafka;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Radar.Api.Domain.Screening;
using Radar.Api.Infrastructure.Messaging;
using Radar.Api.Infrastructure.Persistence;
using Radar.Api.Notifications;
using Radar.Api.Tenancy;
using Radar.Contracts;

namespace Radar.Api.Screening;

/// <summary>
/// Creates a screening in one transaction: resolves the sources of the tenant, finds or creates the subject, reuses the
/// valid cached results, plans the searches and leaves in the outbox one message per search to run, with the previous result
/// of the subject in its source when the reuse of ADR 0012 allows it.
/// </summary>
public sealed partial class ScreeningService(RadarDbContext db, RequestContext context, TimeProvider clock, ILogger<ScreeningService> logger, IOptions<WebhookOptions>? webhooks = null, IOptions<MaintenanceOptions>? maintenance = null, IOptions<OutboxOptions>? outbox = null, PreviousResultFinder? previousResults = null)
{
    /// <summary>Creates the screening, or returns the one created before with the same idempotency key and body.</summary>
    /// <param name="request">The subject and the sources.</param>
    /// <param name="idempotencyKey">Optional key; retrying with it returns the screening already created.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <param name="origin">What starts it: <see cref="ScreeningOrigin.Automatic"/> for scheduled monitoring.</param>
    /// <param name="priority">The class of its searches in the outbox: <see cref="SearchPriority.Bulk"/> for supplier batches and monitoring.</param>
    public async Task<ScreeningCreation> CreateAsync(
        CreateScreeningRequest? request,
        string? idempotencyKey,
        CancellationToken cancellationToken,
        ScreeningOrigin origin = ScreeningOrigin.Manual,
        SearchPriority priority = SearchPriority.Interactive)
    {
        var input = ScreeningInput.From(request, idempotencyKey);
        var tenantId = context.RequiredTenantId;
        var applicationId = context.RequiredApplicationId;

        if (await FindReplayAsync(input, tenantId, applicationId, cancellationToken) is { } replay)
        {
            return replay;
        }

        try
        {
            var strategy = db.Database.CreateExecutionStrategy();
            return await strategy.ExecuteAsync(
                (Input: input, TenantId: tenantId, ApplicationId: applicationId, Origin: origin, Priority: priority),
                (_, state, ct) => CreateInTransactionAsync(state.Input, state.TenantId, state.ApplicationId, state.Origin, state.Priority, ct),
                verifySucceeded: null,
                cancellationToken);
        }
        catch (DbUpdateException exception) when (input.IdempotencyKey is not null && SqlErrors.IsUniqueViolation(exception))
        {
            // Another request with the same key won the race: answer as its replay.
            db.ChangeTracker.Clear();
            var winner = await FindReplayAsync(input, tenantId, applicationId, cancellationToken);
            if (winner is null)
            {
                throw;
            }

            return winner;
        }
    }

    private async Task<ScreeningCreation> CreateInTransactionAsync(ScreeningInput input, Guid tenantId, Guid applicationId, ScreeningOrigin origin, SearchPriority priority, CancellationToken cancellationToken)
    {
        db.ChangeTracker.Clear();
        var now = clock.GetUtcNow();
        var tenantCode = context.RequiredTenantCode;

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        var selection = await db.TenantSources.AsNoTracking()
            .Where(choice => choice.TenantId == tenantId && choice.ApplicationId == applicationId)
            .Join(db.Sources.AsNoTracking(), choice => choice.SourceId, source => source.Id, (_, source) => source)
            .ToListAsync(cancellationToken);
        var candidates = SourceSelection.Resolve(selection, input.Sources);

        var (subject, isNewSubject) = await FindOrAddSubjectAsync(input, tenantId, now, cancellationToken);
        var taxonomy = candidates.Any(UsesRiskTaxonomy) ? await LoadTaxonomyAsync(cancellationToken) : null;
        var policyKey = ScreeningPolicy.Key(applicationId, subject.Id, input, candidates, taxonomy);
        var cached = isNewSubject || input.Refresh
            ? new Dictionary<Guid, Guid>()
            : await FindCachedResultsAsync(subject.Id, candidates, policyKey, now, cancellationToken);

        string? cachedNewsPayload = null;
        var news = candidates.FirstOrDefault(source => source.Code == NewsCoverage.SourceCode);
        if (news is not null && cached.TryGetValue(news.Id, out var newsId))
        {
            // Validate the newest candidate only. Never fall back to an older search
            // with a different scope or read full payloads for unrelated sources.
            cachedNewsPayload = await db.SourceResults.AsNoTracking()
                .Where(result => result.Id == newsId && result.SubjectId == subject.Id && result.SourceId == news.Id &&
                    result.PayloadSchemaVersion == news.PayloadSchemaVersion)
                .Select(result => result.Payload)
                .SingleOrDefaultAsync(cancellationToken);
        }

        var plan = SearchPlanner.Plan(input.Type, input.Country, input.TaxId, candidates, cached, cachedNewsPayload, taxonomy, input.Scope);

        var previous = isNewSubject || previousResults is null
            ? new Dictionary<Guid, PreviousResultDescriptor>()
            : await previousResults.FindAsync(
                tenantId,
                subject.Id,
                plan.Where(planned => planned.Status == SearchStatus.Pending &&
                    !SearchScope.ForeignNameOnly(planned.Source, input.Country, input.Scope)).Select(planned => planned.Source),
                origin,
                input.Refresh,
                policyKey,
                now,
                cancellationToken);

        var screening = new ScreeningRequest
        {
            Id = Guid.CreateVersion7(),
            TenantId = tenantId,
            ApplicationId = applicationId,
            ExternalReference = input.ExternalReference,
            IdempotencyKey = input.IdempotencyKey,
            RequestHash = input.RequestHash,
            Status = ScreeningStatus.Pending,
            RequestedAt = now,
            RequestedBy = context.ActorOrApplication is { Length: > 320 } actor ? actor[..320] : context.ActorOrApplication,
            Origin = origin,
            SearchScope = input.Scope,
            PolicyKey = policyKey,
            SelectedCount = candidates.Count,
            NotApplicableJson = NotApplicableSource.ToJson(SearchPlanner.NotApplicable(input.Type, input.Country, candidates, input.Scope)),
        };
        db.ScreeningRequests.Add(screening);

        var screeningSubject = new ScreeningSubject
        {
            Id = Guid.CreateVersion7(),
            TenantId = tenantId,
            ScreeningRequestId = screening.Id,
            SubjectId = subject.Id,
            Role = ScreeningSubject.MainRole,
            Ordinal = 0,
        };
        db.ScreeningSubjects.Add(screeningSubject);

        var traceParent = MessagingTelemetry.CaptureTraceParent();
        foreach (var planned in plan)
        {
            var search = new SourceSearch
            {
                Id = Guid.CreateVersion7(),
                TenantId = tenantId,
                ScreeningRequestId = screening.Id,
                ScreeningSubjectId = screeningSubject.Id,
                SubjectId = subject.Id,
                SourceId = planned.Source.Id,
                Status = planned.Status,
                FromCache = planned.CachedResultId is not null,
                ErrorCode = planned.ErrorCode,
                ErrorMessage = planned.ErrorMessage,
                CreatedAt = now,
            };
            db.SourceSearches.Add(search);

            switch (planned.Status)
            {
                case SearchStatus.Pending:
                    search.SourceResultId = Guid.CreateVersion7();
                    db.OutboxMessages.Add(ToOutbox(screening, search, planned.Source, subject.Id, input, tenantCode, taxonomy, previous.GetValueOrDefault(planned.Source.Id), traceParent, ExpiryFor(screening.RequestedAt), priority));
                    break;
                case SearchStatus.Completed:
                    search.SourceResultId = planned.CachedResultId;
                    search.StartedAt = now;
                    search.CompletedAt = now;
                    search.DurationMs = 0;
                    break;
                default:
                    search.CompletedAt = now;
                    break;
            }
        }

        await db.SaveChangesAsync(cancellationToken);

        var pending = plan.Count(planned => planned.Status == SearchStatus.Pending);
        if (pending == 0 && await ScreeningCompletion.TryCompleteAsync(db, screening, now, cancellationToken, webhooks?.Value.PublicBaseUrl))
        {
            await db.SaveChangesAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);

        LogCreated(
            screening.Id,
            tenantCode,
            pending,
            plan.Count(planned => planned.Status == SearchStatus.Completed),
            plan.Count(planned => planned.Status == SearchStatus.Skipped));
        return new ScreeningCreation(screening.Id, Replayed: false);
    }

    private async Task<ScreeningCreation?> FindReplayAsync(ScreeningInput input, Guid tenantId, Guid applicationId, CancellationToken cancellationToken)
    {
        if (input.IdempotencyKey is not { } key)
        {
            return null;
        }

        var existing = await db.ScreeningRequests.AsNoTracking()
            .Where(screening => screening.TenantId == tenantId && screening.ApplicationId == applicationId && screening.IdempotencyKey == key)
            .Select(screening => new { screening.Id, screening.RequestHash })
            .SingleOrDefaultAsync(cancellationToken);
        if (existing is null)
        {
            return null;
        }

        if (!string.Equals(existing.RequestHash, input.RequestHash, StringComparison.Ordinal))
        {
            throw new DomainException(
                RadarErrors.IdempotencyConflict,
                "This Idempotency-Key was already used with a different request. Use a new key for each request.");
        }

        return new ScreeningCreation(existing.Id, Replayed: true);
    }

    /// <summary>Finds the subject holding a range lock on its key, so two concurrent screenings never create it twice.</summary>
    private async Task<(Subject Subject, bool IsNew)> FindOrAddSubjectAsync(ScreeningInput input, Guid tenantId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var key = input.SubjectKey;
        var existing = await db.Subjects
            .FromSql($"SELECT * FROM radar.subjects WITH (UPDLOCK, HOLDLOCK) WHERE tenant_id = {tenantId} AND subject_key = CAST({key} AS char(64))")
            .AsNoTracking()
            .SingleOrDefaultAsync(cancellationToken);
        if (existing is not null)
        {
            if (existing.TaxIdType is null && input.DocumentType is not null)
            {
                await db.Subjects.Where(subject => subject.Id == existing.Id)
                    .ExecuteUpdateAsync(set => set.SetProperty(subject => subject.TaxIdType, input.DocumentType), cancellationToken);
                existing.TaxIdType = input.DocumentType;
            }

            return (existing, false);
        }

        var subject = new Subject
        {
            Id = Guid.CreateVersion7(),
            TenantId = tenantId,
            SubjectType = input.Type,
            Country = input.Country,
            TaxId = input.TaxId,
            TaxIdType = input.DocumentType,
            FullName = input.Name,
            NormalizedName = input.NormalizedName,
            SubjectKey = key,
            CreatedAt = now,
        };
        db.Subjects.Add(subject);
        return (subject, true);
    }

    /// <summary>The most recent valid and complete result of the subject in each source that caches.</summary>
    private async Task<IReadOnlyDictionary<Guid, Guid>> FindCachedResultsAsync(Guid subjectId, IReadOnlyList<Source> candidates, string policyKey, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var cacheable = candidates.Where(source => source.CacheTtlHours > 0).Select(source => source.Id).ToList();
        if (cacheable.Count == 0)
        {
            return new Dictionary<Guid, Guid>();
        }

        var results = await db.SourceResults.AsNoTracking()
            .Where(result => result.SubjectId == subjectId && cacheable.Contains(result.SourceId) && result.ExpiresAt > now && !result.IsPartial)
            .Select(result => new
            {
                result.Id, result.SourceId, result.RetrievedAt, result.PayloadSchemaVersion,
                Compatible = db.SourceSearches.Any(search => search.Id == result.SourceSearchId &&
                    db.ScreeningRequests.Any(request => request.Id == search.ScreeningRequestId && request.PolicyKey == policyKey)),
            })
            .ToListAsync(cancellationToken);

        return results
            .GroupBy(result => result.SourceId)
            .Select(group => group.MaxBy(result => result.RetrievedAt)!)
            .Where(result => result.Compatible && candidates.Any(s => s.Id == result.SourceId && s.PayloadSchemaVersion == result.PayloadSchemaVersion))
            .ToDictionary(result => result.SourceId, result => result.Id);
    }

    private async Task<IReadOnlyList<RiskCategoryDescriptor>> LoadTaxonomyAsync(CancellationToken cancellationToken)
    {
        var categories = await db.RiskCategories.AsNoTracking()
            .Include(category => category.Terms)
            .OrderBy(category => category.Number)
            .ToListAsync(cancellationToken);

        return
        [
            .. categories.Select(category => new RiskCategoryDescriptor
            {
                Number = category.Number,
                Code = category.Code,
                Name = category.Name,
                Definition = category.Definition,
                DefaultSeverity = category.DefaultSeverity,
                Terms =
                [
                    .. category.Terms
                        .OrderBy(term => term.Language, StringComparer.Ordinal)
                        .ThenBy(term => term.Term, StringComparer.Ordinal)
                        .Select(term => new RiskTermDescriptor { Language = term.Language, Term = term.Term }),
                ],
            }),
        ];
    }

    private OutboxMessage ToOutbox(
        ScreeningRequest screening,
        SourceSearch search,
        Source source,
        Guid subjectId,
        ScreeningInput input,
        string tenantCode,
        IReadOnlyList<RiskCategoryDescriptor>? taxonomy,
        PreviousResultDescriptor? previous,
        string? traceParent,
        DateTimeOffset expiresAt,
        SearchPriority priority)
    {
        using var settings = JsonDocument.Parse(source.Settings);
        var message = new SearchRequestedMessage
        {
            MessageId = Guid.CreateVersion7(),
            SearchId = search.Id,
            ResultId = search.SourceResultId!.Value,
            ScreeningRequestId = screening.Id,
            TenantCode = tenantCode,
            RequestedAt = screening.RequestedAt,
            ExpiresAt = expiresAt,
            Source = new SourceDescriptor
            {
                Code = source.Code,
                TimeoutSeconds = source.TimeoutSeconds,
                MaxConcurrency = source.MaxConcurrency,
                PayloadSchemaVersion = source.PayloadSchemaVersion,
                Settings = settings.RootElement.Clone(),
            },
            Subject = input.SubjectFor(subjectId, source),
            RiskTaxonomy = UsesRiskTaxonomy(source) ? taxonomy : null,
            Previous = previous,
        };

        return new OutboxMessage
        {
            Id = message.MessageId,
            Topic = Topics.SearchRequested((outbox?.Value.SlowSources ?? new SlowSourcesOptions()).ProfileFor(source.Code, source.ExecutionProfile)),
            MessageKey = search.Id.ToString(),
            EventType = EventTypes.SearchRequested,
            Payload = ContractJson.Serialize(message),
            SourceSearchId = search.Id,
            TraceParent = traceParent,
            CreatedAt = screening.RequestedAt,
            Priority = priority,
            TenantId = screening.TenantId,
        };
    }

    /// <summary>
    /// The same deadline that maintenance applies to a search not yet dispatched: the request time plus the search timeout, or
    /// plus the queue timeout when the execution deadline counts from the dispatch (the relay then sets it again).
    /// </summary>
    private DateTimeOffset ExpiryFor(DateTimeOffset requestedAt)
    {
        var settings = maintenance?.Value ?? new MaintenanceOptions();
        return requestedAt.AddMinutes(Math.Max(1, settings.DeadlineFromDispatch ? settings.QueueTimeoutMinutes : settings.SearchTimeoutMinutes));
    }

    private static bool UsesRiskTaxonomy(Source source) =>
        SourceSettings.Parse(source.Settings).GetBool("usesRiskTaxonomy", false);

    [LoggerMessage(Level = LogLevel.Information, Message = "Screening {ScreeningId} of tenant {TenantCode} created: {Pending} searches to run, {Cached} from the cache, {Skipped} skipped")]
    private partial void LogCreated(Guid screeningId, string tenantCode, int pending, int cached, int skipped);
}
