using Microsoft.EntityFrameworkCore;
using Radar.Api.Domain.Screening;
using Radar.Api.Infrastructure.Persistence;

namespace Radar.Api.Infrastructure.Messaging;

/// <summary>
/// Priority Queue with anti-starvation (ADR 0011, step 2): the interactive searches go first, but a share of each batch is
/// kept for the bulk ones while they wait, so a monitoring run never stops completely. The interactive searches take the
/// part of the share the bulk ones do not use. Within a class, the oldest first. The batch lists the interactive messages
/// first, so they get the free slots of a source at its limit before the bulk ones.
/// </summary>
/// <param name="bulkShare">Fraction of the batch kept for the bulk searches (0–1); at least one message when it is not 0.</param>
public sealed class PriorityDispatchPolicy(double bulkShare) : IOutboxDispatchPolicy
{
    /// <inheritdoc />
    public async Task<List<OutboxMessage>> TakeAsync(RadarDbContext db, int batchSize, bool enforceSourceConcurrency, CancellationToken cancellationToken)
    {
        var reserved = BulkSlots(batchSize, bulkShare);
        var interactive = await ReadAsync(db, SearchPriority.Interactive, batchSize - reserved, enforceSourceConcurrency, after: null, cancellationToken);
        var bulk = await ReadAsync(db, SearchPriority.Bulk, batchSize - interactive.Count, enforceSourceConcurrency, after: null, cancellationToken);
        if (interactive.Count == batchSize - reserved && interactive.Count + bulk.Count < batchSize)
        {
            interactive.AddRange(await ReadAsync(
                db,
                SearchPriority.Interactive,
                batchSize - interactive.Count - bulk.Count,
                enforceSourceConcurrency,
                interactive.LastOrDefault(),
                cancellationToken));
        }

        return [.. interactive, .. bulk];
    }

    /// <summary>The messages of the batch kept for the bulk class: the share rounded, and at least one unless the share is 0.</summary>
    internal static int BulkSlots(int batchSize, double share) =>
        double.IsNaN(share) || share <= 0
            ? 0
            : Math.Clamp((int)Math.Round(batchSize * Math.Min(share, 1), MidpointRounding.AwayFromZero), 1, batchSize);

    /// <summary>The oldest pending messages of a class, after <paramref name="after"/> when the class was already read in this round.</summary>
    private static async Task<List<OutboxMessage>> ReadAsync(
        RadarDbContext db,
        SearchPriority priority,
        int count,
        bool enforceSourceConcurrency,
        OutboxMessage? after,
        CancellationToken cancellationToken)
    {
        if (count <= 0)
        {
            return [];
        }

        var level = (byte)priority;
        var afterAt = after?.CreatedAt ?? DateTimeOffset.MinValue;
        var afterId = after?.Id ?? Guid.Empty;
        return enforceSourceConcurrency
            ? await db.OutboxMessages
                .FromSql($"""
                    SELECT TOP ({count}) o.* FROM radar.outbox_messages AS o WITH (UPDLOCK, READPAST, ROWLOCK)
                    WHERE o.published_at IS NULL AND o.parked_at IS NULL AND o.priority = {level}
                      AND (o.created_at > {afterAt} OR (o.created_at = {afterAt} AND o.id > {afterId}))
                      AND (o.source_search_id IS NULL OR NOT EXISTS (
                          SELECT 1 FROM radar.source_searches AS s
                          JOIN radar.sources AS src ON src.id = s.source_id
                          WHERE s.id = o.source_search_id
                            AND (SELECT COUNT(*) FROM radar.source_searches AS r WHERE r.source_id = src.id AND r.status = N'Running') >= src.max_concurrency))
                    ORDER BY o.created_at, o.id
                    """)
                .ToListAsync(cancellationToken)
            : await db.OutboxMessages
                .FromSql($"""
                    SELECT TOP ({count}) o.* FROM radar.outbox_messages AS o WITH (UPDLOCK, READPAST, ROWLOCK)
                    WHERE o.published_at IS NULL AND o.parked_at IS NULL AND o.priority = {level}
                      AND (o.created_at > {afterAt} OR (o.created_at = {afterAt} AND o.id > {afterId}))
                    ORDER BY o.created_at, o.id
                    """)
                .ToListAsync(cancellationToken);
    }
}
