using Microsoft.EntityFrameworkCore;
using Radar.Api.Domain.Screening;
using Radar.Api.Infrastructure.Persistence;

namespace Radar.Api.Infrastructure.Messaging;

/// <summary>
/// Priority Queue with a fair share per tenant (ADR 0011, step 3): the classes split the batch as in
/// <see cref="PriorityDispatchPolicy"/>, and within each class the tenants take turns (round-robin by age), so a tenant
/// with a large run does not hold back the searches of another. The messages without a tenant take their turn as one more.
/// </summary>
/// <param name="bulkShare">Fraction of the batch kept for the bulk searches (0–1); at least one message when it is not 0.</param>
public sealed class PriorityFairDispatchPolicy(double bulkShare) : IOutboxDispatchPolicy
{
    /// <inheritdoc />
    public async Task<List<OutboxMessage>> TakeAsync(RadarDbContext db, int batchSize, bool enforceSourceConcurrency, CancellationToken cancellationToken)
    {
        var interactive = await CandidatesAsync(db, SearchPriority.Interactive, batchSize, enforceSourceConcurrency, cancellationToken);
        var bulk = await CandidatesAsync(db, SearchPriority.Bulk, batchSize, enforceSourceConcurrency, cancellationToken);
        var reserved = Math.Min(PriorityDispatchPolicy.BulkSlots(batchSize, bulkShare), bulk.Count);
        var chosen = interactive.Take(batchSize - reserved).ToList();
        chosen.AddRange(bulk.Take(batchSize - chosen.Count));
        if (chosen.Count == 0)
        {
            return [];
        }

        // The candidates are ranked without locks; only the chosen rows are locked, skipping those another relay took meanwhile.
        var locked = await db.OutboxMessages
            .FromSql($"SELECT * FROM radar.outbox_messages WITH (UPDLOCK, READPAST, ROWLOCK)")
            .Where(message => chosen.Contains(message.Id) && message.PublishedAt == null && message.ParkedAt == null)
            .ToDictionaryAsync(message => message.Id, cancellationToken);
        return [.. chosen.Where(locked.ContainsKey).Select(id => locked[id])];
    }

    /// <summary>The ids of the pending messages of a class in turn order: the oldest of each tenant, then the second of each, and so on.</summary>
    private static Task<List<Guid>> CandidatesAsync(
        RadarDbContext db,
        SearchPriority priority,
        int count,
        bool enforceSourceConcurrency,
        CancellationToken cancellationToken)
    {
        var level = (byte)priority;
        return enforceSourceConcurrency
            ? db.Database.SqlQuery<Guid>($"""
                SELECT TOP ({count}) c.id AS Value FROM (
                    SELECT o.id, o.created_at, ROW_NUMBER() OVER (PARTITION BY o.tenant_id ORDER BY o.created_at, o.id) AS turn
                    FROM radar.outbox_messages AS o WITH (READPAST)
                    WHERE o.published_at IS NULL AND o.parked_at IS NULL AND o.priority = {level}
                      AND (o.source_search_id IS NULL OR NOT EXISTS (
                          SELECT 1 FROM radar.source_searches AS s
                          JOIN radar.sources AS src ON src.id = s.source_id
                          WHERE s.id = o.source_search_id
                            AND (SELECT COUNT(*) FROM radar.source_searches AS r WHERE r.source_id = src.id AND r.status = N'Running') >= src.max_concurrency))
                ) AS c
                ORDER BY c.turn, c.created_at, c.id
                """).ToListAsync(cancellationToken)
            : db.Database.SqlQuery<Guid>($"""
                SELECT TOP ({count}) c.id AS Value FROM (
                    SELECT o.id, o.created_at, ROW_NUMBER() OVER (PARTITION BY o.tenant_id ORDER BY o.created_at, o.id) AS turn
                    FROM radar.outbox_messages AS o WITH (READPAST)
                    WHERE o.published_at IS NULL AND o.parked_at IS NULL AND o.priority = {level}
                ) AS c
                ORDER BY c.turn, c.created_at, c.id
                """).ToListAsync(cancellationToken);
    }
}
