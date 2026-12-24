using Radar.Api.Infrastructure.Persistence;
using Radar.Contracts;

namespace Radar.Api.Results;

/// <summary>Turns the call events of a result message into rows, sanitizing them again: the worker is not trusted to have redacted.</summary>
internal static class SourceCallLog
{
    public static void Add(RadarDbContext db, SourceSearch search, string sourceCode, IReadOnlyList<SourceCallEvent>? calls, DateTimeOffset now)
    {
        if (calls is not { Count: > 0 })
        {
            return;
        }

        foreach (var call in calls.Where(call => call is not null).DistinctBy(call => call.Attempt).Take(SourceCallRedactor.MaxEventsPerSearch))
        {
            db.SourceSearchCalls.Add(new SourceSearchCall
            {
                Id = Guid.NewGuid(),
                TenantId = search.TenantId,
                ScreeningRequestId = search.ScreeningRequestId,
                SourceSearchId = search.Id,
                SourceCode = sourceCode,
                Attempt = call.Attempt,
                Outcome = call.Outcome == SourceCallOutcomes.Succeeded ? SourceCallOutcomes.Succeeded : SourceCallOutcomes.Failed,
                ErrorCode = ColumnLengths.Cut(call.ErrorCode, ColumnLengths.ErrorCode),
                Retryable = call.Retryable,
                Host = SourceCallRedactor.HostOf($"https://{call.Host}"),
                HttpStatus = call.HttpStatus,
                DurationMs = Math.Max(0, call.DurationMs),
                RetryAfterSeconds = call.RetryAfterSeconds,
                BackoffMs = call.BackoffMs,
                Detail = SourceCallRedactor.Detail(call.Detail),
                FaultKind = SourceCallRedactor.FaultKind(call.FaultKind),
                Phase = SourceCallRedactor.Phase(call.Phase),
                ExceptionType = SourceCallRedactor.ExceptionType(call.ExceptionType),
                CreatedAt = now,
            });
        }
    }
}
