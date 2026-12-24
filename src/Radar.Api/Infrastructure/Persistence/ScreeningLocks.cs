using Microsoft.EntityFrameworkCore;

namespace Radar.Api.Infrastructure.Persistence;

/// <summary>
/// Serializes the writers of a screening (the relay, the ingestion of results and the maintenance): inside its
/// transaction, each one locks the screening row before touching its searches, so a screening is never completed twice
/// and its webhook is queued once. The relay locks its outbox rows first (with <c>READPAST</c>, so it never waits for them).
/// </summary>
public static class ScreeningLocks
{
    /// <summary>The screening, locked (<c>UPDLOCK</c>) until the transaction ends; null when it does not exist.</summary>
    public static Task<ScreeningRequest?> LockAsync(RadarDbContext db, Guid screeningId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        return db.ScreeningRequests
            .FromSql($"SELECT * FROM radar.screening_requests WITH (UPDLOCK, ROWLOCK) WHERE id = {screeningId}")
            .IgnoreQueryFilters()
            .SingleOrDefaultAsync(cancellationToken);
    }
}
