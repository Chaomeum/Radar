using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Radar.Api.Domain.Screening;
using Radar.Api.Infrastructure.Persistence;
using Radar.Api.Notifications;
using Radar.Api.Screening;
using Radar.Contracts;

namespace Radar.Api.Results;

/// <summary>
/// Stores what a worker answered for a search and, when it was the last one, completes the screening. Idempotent: a
/// repeated or late message for a search that already finished is ignored, so the at-least-once delivery of Kafka is safe.
/// </summary>
/// <remarks>
/// It runs outside any HTTP request, so it reads with <c>IgnoreQueryFilters</c> and takes the tenant from the search.
/// </remarks>
public sealed partial class SearchResultsIngestor(RadarDbContext db, TimeProvider clock, ILogger<SearchResultsIngestor> logger, IOptions<WebhookOptions>? webhooks = null)
{
    private const decimal MaxAmount = 999_999_999_999_999.9999m;

    /// <summary>Stores the result of a search that finished.</summary>
    /// <returns><see langword="true"/> if it was stored; <see langword="false"/> if the message was ignored.</returns>
    public Task<bool> CompleteAsync(SearchCompletedMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        var strategy = db.Database.CreateExecutionStrategy();
        return strategy.ExecuteAsync(
            message,
            (_, state, ct) => CompleteInTransactionAsync(state, ct),
            verifySucceeded: null,
            cancellationToken);
    }

    /// <summary>Marks as failed a search that a worker could not run.</summary>
    /// <returns><see langword="true"/> if it was stored; <see langword="false"/> if the message was ignored.</returns>
    public Task<bool> FailAsync(SearchFailedMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        var strategy = db.Database.CreateExecutionStrategy();
        return strategy.ExecuteAsync(
            message,
            (_, state, ct) => FailInTransactionAsync(state, ct),
            verifySucceeded: null,
            cancellationToken);
    }

    private async Task<bool> CompleteInTransactionAsync(SearchCompletedMessage message, CancellationToken cancellationToken)
    {
        db.ChangeTracker.Clear();
        var now = clock.GetUtcNow();

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var target = await LockSearchAsync(message.SearchId, message.SourceCode, cancellationToken);
        if (target is not { } found)
        {
            return false;
        }

        var (screening, search, source) = found;

        if (search.SourceResultId != message.ResultId)
        {
            LogResultMismatch(search.Id, message.ResultId, search.SourceResultId);
            return false;
        }

        var tenantCode = await db.Tenants.AsNoTracking()
            .Where(tenant => tenant.Id == search.TenantId)
            .Select(tenant => tenant.Code)
            .SingleAsync(cancellationToken);

        var retrievedAt = message.CompletedAt < now ? message.CompletedAt : now;
        var result = new SourceResult
        {
            Id = message.ResultId,
            TenantId = search.TenantId,
            SubjectId = search.SubjectId,
            SourceId = search.SourceId,
            SourceSearchId = search.Id,
            HasMatches = message.HasMatches,
            MatchCount = Math.Max(0, message.MatchCount),
            Summary = ColumnLengths.Cut(message.Summary, ColumnLengths.Summary),
            Payload = PayloadOf(message.Payload),
            PayloadSchemaVersion = Math.Max(1, message.PayloadSchemaVersion),
            RetrievedAt = retrievedAt,
            ExpiresAt = message.IsPartial ? retrievedAt : retrievedAt.AddHours(source.CacheTtlHours),
            IsPartial = message.IsPartial,
        };

        foreach (var finding in message.Findings ?? Array.Empty<FindingMessage>())
        {
            if (ToFinding(finding, result, result.Findings.Count) is { } stored)
            {
                result.Findings.Add(stored);
            }
            else
            {
                LogFindingDiscarded(search.Id, source.Code);
            }
        }

        foreach (var evidence in message.Evidences ?? Array.Empty<EvidenceMessage>())
        {
            if (ToEvidence(evidence, result, tenantCode, now) is { } stored)
            {
                result.Evidences.Add(stored);
            }
            else
            {
                LogEvidenceDiscarded(search.Id, source.Code, evidence?.BlobPath);
            }
        }

        db.SourceResults.Add(result);
        search.Status = SearchStatus.Completed;
        search.ErrorCode = null;
        search.ErrorMessage = null;
        Finish(search, message.DurationMs, message.Attempts, now);
        SourceCallLog.Add(db, search, source.Code, message.Calls, now);

        await db.SaveChangesAsync(cancellationToken);
        var completed = await ScreeningCompletion.TryCompleteAsync(db, screening, now, cancellationToken, webhooks?.Value.PublicBaseUrl);
        if (completed)
        {
            await db.SaveChangesAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        LogCompleted(search.Id, source.Code, result.MatchCount, result.Findings.Count, completed);
        return true;
    }

    private async Task<bool> FailInTransactionAsync(SearchFailedMessage message, CancellationToken cancellationToken)
    {
        db.ChangeTracker.Clear();
        var now = clock.GetUtcNow();

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var target = await LockSearchAsync(message.SearchId, message.SourceCode, cancellationToken);
        if (target is not { } found)
        {
            return false;
        }

        var (screening, search, source) = found;

        search.Status = message.ErrorCode == SearchErrorCodes.Expired ? SearchStatus.Expired : SearchStatus.Failed;
        search.SourceResultId = null;
        search.ErrorCode = ColumnLengths.Cut(message.ErrorCode, ColumnLengths.ErrorCode) ?? SearchErrorCodes.WorkerError;
        search.ErrorMessage = ColumnLengths.Cut(message.ErrorMessage, ColumnLengths.ErrorMessage);
        Finish(search, message.DurationMs, message.Attempts, now);
        SourceCallLog.Add(db, search, source.Code, message.Calls, now);

        await db.SaveChangesAsync(cancellationToken);
        var completed = await ScreeningCompletion.TryCompleteAsync(db, screening, now, cancellationToken, webhooks?.Value.PublicBaseUrl);
        if (completed)
        {
            await db.SaveChangesAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        LogFailed(search.Id, source.Code, search.ErrorCode, message.Retryable, completed);
        return true;
    }

    /// <summary>
    /// Locks the screening of the search (the same lock that the creation and the maintenance take) and loads the search,
    /// or explains in the log why the message does not apply.
    /// </summary>
    private async Task<(ScreeningRequest Screening, SourceSearch Search, Source Source)?> LockSearchAsync(Guid searchId, string? sourceCode, CancellationToken cancellationToken)
    {
        var screeningId = await db.SourceSearches.IgnoreQueryFilters().AsNoTracking()
            .Where(search => search.Id == searchId)
            .Select(search => (Guid?)search.ScreeningRequestId)
            .SingleOrDefaultAsync(cancellationToken);
        if (screeningId is not { } id)
        {
            LogUnknownSearch(searchId, sourceCode);
            return null;
        }

        var screening = await ScreeningLocks.LockAsync(db, id, cancellationToken);
        if (screening is null)
        {
            LogUnknownSearch(searchId, sourceCode);
            return null;
        }

        var search = await db.SourceSearches.IgnoreQueryFilters()
            .Include(candidate => candidate.Source)
            .SingleAsync(candidate => candidate.Id == searchId, cancellationToken);
        var source = search.Source ?? throw new InvalidOperationException($"The search {searchId} lost its source.");

        if (search.Status is not (SearchStatus.Pending or SearchStatus.Running))
        {
            LogAlreadyFinished(searchId, source.Code, search.Status);
            return null;
        }

        if (!string.Equals(source.Code, sourceCode, StringComparison.OrdinalIgnoreCase))
        {
            LogSourceMismatch(searchId, source.Code, sourceCode);
            return null;
        }

        return (screening, search, source);
    }

    private static void Finish(SourceSearch search, int durationMs, int attempts, DateTimeOffset now)
    {
        search.DurationMs = Math.Max(0, durationMs);
        search.Attempts = Math.Max(search.Attempts, attempts);
        search.StartedAt ??= now;
        search.CompletedAt = now;
    }

    /// <summary>The payload as stored: <c>radar.source_results.payload</c> only accepts a JSON object or array.</summary>
    internal static string PayloadOf(JsonElement payload) => payload.ValueKind switch
    {
        JsonValueKind.Object or JsonValueKind.Array => payload.GetRawText(),
        JsonValueKind.Undefined or JsonValueKind.Null => "{}",
        _ => $$"""{"value":{{payload.GetRawText()}}}""",
    };

    private static Finding? ToFinding(FindingMessage? finding, SourceResult result, int ordinal)
    {
        var findingType = ColumnLengths.Cut(finding?.FindingType, ColumnLengths.FindingType);
        if (finding is null || findingType is null)
        {
            return null;
        }

        return new Finding
        {
            Id = Guid.CreateVersion7(),
            TenantId = result.TenantId,
            SourceResultId = result.Id,
            SourceId = result.SourceId,
            Ordinal = ordinal,
            FindingType = findingType,
            RiskCategory = ColumnLengths.Cut(finding.RiskCategory, ColumnLengths.RiskCategory),
            Severity = Severities.Normalize(finding.Severity),
            Criterion = ColumnLengths.Cut(finding.Criterion, ColumnLengths.Criterion),
            Involvement = ColumnLengths.Cut(finding.Involvement, ColumnLengths.Involvement),
            ClassifierVersion = ColumnLengths.Cut(finding.ClassifierVersion, ColumnLengths.ClassifierVersion),
            Relevance = finding.Relevance is { } relevance ? Math.Round(Math.Clamp(relevance, 0m, 1m), 4) : null,
            MatchedName = ColumnLengths.Cut(finding.MatchedName, ColumnLengths.MatchedName),
            MatchedDocument = ColumnLengths.Cut(finding.MatchedDocument, ColumnLengths.MatchedDocument),
            Score = finding.Score is { } score ? Math.Round(Math.Clamp(score, 0m, 100m), 2) : null,
            Description = ColumnLengths.Cut(finding.Description, ColumnLengths.Description) ?? "No description.",
            EventDate = finding.EventDate,
            Amount = finding.Amount is { } amount ? Math.Round(Math.Clamp(amount, -MaxAmount, MaxAmount), 4) : null,
            Url = SafeUrl(finding.Url),
        };
    }

    private static Evidence? ToEvidence(EvidenceMessage? evidence, SourceResult result, string tenantCode, DateTimeOffset now)
    {
        if (evidence is null
            || evidence.BlobPath is not { Length: > 0 and <= ColumnLengths.BlobPath } blobPath
            || !EvidenceFolders.Contains(tenantCode, blobPath))
        {
            return null;
        }

        var kind = ColumnLengths.Cut(evidence.Kind, ColumnLengths.EvidenceKind);
        var hash = ColumnLengths.Cut(evidence.ContentHash, ColumnLengths.ContentHash);
        if (kind is null || hash is null)
        {
            return null;
        }

        return new Evidence
        {
            Id = Guid.CreateVersion7(),
            TenantId = result.TenantId,
            SourceResultId = result.Id,
            Ordinal = result.Evidences.Count,
            Kind = kind,
            BlobPath = blobPath,
            ContentHash = hash,
            SourceUrl = SafeUrl(evidence.SourceUrl),
            CreatedAt = now,
        };
    }

    /// <summary>Only absolute http(s) links reach the applications, so a stored link can never run script in a browser.</summary>
    internal static string? SafeUrl(string? url)
    {
        var value = ColumnLengths.Cut(url, ColumnLengths.Url);
        return value is not null
            && Uri.TryCreate(value, UriKind.Absolute, out var uri)
            && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp)
            ? value
            : null;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Search {SearchId} of {SourceCode} completed: {MatchCount} matches, {FindingCount} findings; screening completed: {ScreeningCompleted}")]
    private partial void LogCompleted(Guid searchId, string sourceCode, int matchCount, int findingCount, bool screeningCompleted);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Search {SearchId} of {SourceCode} failed with {ErrorCode} (retryable: {Retryable}); screening completed: {ScreeningCompleted}")]
    private partial void LogFailed(Guid searchId, string sourceCode, string errorCode, bool retryable, bool screeningCompleted);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Ignored a message for the unknown search {SearchId} of {SourceCode}")]
    private partial void LogUnknownSearch(Guid searchId, string? sourceCode);

    [LoggerMessage(Level = LogLevel.Information, Message = "Ignored a repeated or late message for the search {SearchId} of {SourceCode}, which is already {Status}")]
    private partial void LogAlreadyFinished(Guid searchId, string sourceCode, SearchStatus status);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Ignored a message for the search {SearchId}: it belongs to {SourceCode}, not to {MessageSourceCode}")]
    private partial void LogSourceMismatch(Guid searchId, string sourceCode, string? messageSourceCode);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Ignored a result for the search {SearchId}: it came with the result id {ResultId}, the search expects {ExpectedResultId}")]
    private partial void LogResultMismatch(Guid searchId, Guid resultId, Guid? expectedResultId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Discarded a finding without type in the search {SearchId} of {SourceCode}")]
    private partial void LogFindingDiscarded(Guid searchId, string sourceCode);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Discarded the evidence {BlobPath} of the search {SearchId} of {SourceCode}: it is outside the folder of the tenant or incomplete")]
    private partial void LogEvidenceDiscarded(Guid searchId, string sourceCode, string? blobPath);
}
