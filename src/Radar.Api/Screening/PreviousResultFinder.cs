using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Radar.Api.Domain.Screening;
using Radar.Api.Infrastructure.Persistence;
using Radar.Contracts;

namespace Radar.Api.Screening;

/// <summary>
/// Finds, for each source about to be searched, the last complete result of the same subject of the tenant, to attach to its
/// request (ADR 0012, point 4). Reusing never blocks a screening: a failed lookup is logged and the search goes without it.
/// </summary>
public sealed partial class PreviousResultFinder(RadarDbContext db, IOptions<PreviousResultOptions> options, ILogger<PreviousResultFinder> logger)
{
    /// <summary>The tag of its SQL queries, to tell them apart in a trace.</summary>
    public const string QueryTag = "previous-result";

    /// <summary>The <c>sources.settings</c> key with the maximum age, in days, of the result attached; 0 (default) is off.</summary>
    public const string MaxDaysSetting = "previousResultMaxDays";

    private const int MaxDaysLimit = 3650;

    /// <summary>The previous result to attach to the search of each source, by source id; sources without one are absent.</summary>
    /// <param name="tenantId">The tenant of the screening; results of other tenants are never attached.</param>
    /// <param name="subjectId">The subject of the tenant.</param>
    /// <param name="sources">The sources whose searches will run.</param>
    /// <param name="origin">Who starts the screening: a refresh asked by a person or an application attaches nothing.</param>
    /// <param name="refresh">Whether the screening skips the cache.</param>
    /// <param name="policyKey">Effective screening policy required for reuse.</param>
    /// <param name="now">The time of the screening.</param>
    /// <param name="cancellationToken">Cancels the lookup.</param>
    public async Task<IReadOnlyDictionary<Guid, PreviousResultDescriptor>> FindAsync(
        Guid tenantId,
        Guid subjectId,
        IEnumerable<Source> sources,
        ScreeningOrigin origin,
        bool refresh,
        string policyKey,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(sources);
        var settings = options.Value;
        var found = new Dictionary<Guid, PreviousResultDescriptor>();

        // A manual refresh is how a person forces a fresh classification; the monitoring refresh still uses it (ADR 0012 point 6).
        if (settings.Mode == ReuseMode.Off || (refresh && origin == ScreeningOrigin.Manual))
        {
            return found;
        }

        foreach (var source in sources)
        {
            try
            {
                if (await FindOneAsync(tenantId, subjectId, source, settings, policyKey, now, cancellationToken) is { } previous)
                {
                    found[source.Id] = previous;
                }
            }
            catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
            {
                LogLookupFailed(exception, source.Code);
            }
        }

        return found;
    }

    private async Task<PreviousResultDescriptor?> FindOneAsync(Guid tenantId, Guid subjectId, Source source, PreviousResultOptions settings, string policyKey, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var maxDays = Math.Clamp(SourceSettings.Parse(source.Settings).GetInt(MaxDaysSetting, 0), 0, MaxDaysLimit);
        if (maxDays == 0)
        {
            return null;
        }

        var since = now.AddDays(-maxDays);
        var maxBytes = settings.MaxBytes;
        var latest = await db.SourceResults.AsNoTracking()
            .TagWith(QueryTag)
            .Where(result => result.TenantId == tenantId
                && result.SubjectId == subjectId
                && result.SourceId == source.Id
                && !result.IsPartial
                && result.PayloadSchemaVersion == source.PayloadSchemaVersion
                && result.RetrievedAt >= since)
            .OrderByDescending(result => result.RetrievedAt)
            // A payload with more characters than bytes allowed is never read: each character takes at least one UTF-8 byte.
            .Select(result => new
            {
                result.RetrievedAt, result.PayloadSchemaVersion,
                Compatible = db.SourceSearches.Any(search => search.Id == result.SourceSearchId &&
                    db.ScreeningRequests.Any(request => request.Id == search.ScreeningRequestId && request.PolicyKey == policyKey)),
                Payload = result.Payload.Length <= maxBytes ? result.Payload : null,
            })
            .FirstOrDefaultAsync(cancellationToken);
        if (latest is null || !latest.Compatible)
        {
            return null;
        }

        if (latest.Payload is null || Encoding.UTF8.GetByteCount(latest.Payload) > maxBytes)
        {
            LogTooLarge(source.Code, maxBytes);
            return null;
        }

        using var payload = JsonDocument.Parse(latest.Payload);
        return new PreviousResultDescriptor
        {
            RetrievedAt = latest.RetrievedAt,
            PayloadSchemaVersion = latest.PayloadSchemaVersion,
            Payload = payload.RootElement.Clone(),
            Mode = settings.Mode,
        };
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not look up the previous result of {SourceCode}; the search goes without it")]
    private partial void LogLookupFailed(Exception exception, string sourceCode);

    [LoggerMessage(Level = LogLevel.Information, Message = "The previous result of {SourceCode} is over {MaxBytes} bytes; the search goes without it")]
    private partial void LogTooLarge(string sourceCode, int maxBytes);
}
