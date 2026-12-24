using Microsoft.EntityFrameworkCore;
using Radar.Api.Infrastructure.Persistence;

namespace Radar.Api.Infrastructure.Messaging;

/// <summary>The oldest pending messages first, whatever the class of the search: the order of the relay before ADR 0011.</summary>
public sealed class FifoDispatchPolicy : IOutboxDispatchPolicy
{
    /// <inheritdoc />
    public Task<List<OutboxMessage>> TakeAsync(RadarDbContext db, int batchSize, bool enforceSourceConcurrency, CancellationToken cancellationToken) =>
        enforceSourceConcurrency
            ? db.OutboxMessages
                .FromSql($"""
                    SELECT TOP ({batchSize}) o.* FROM radar.outbox_messages AS o WITH (UPDLOCK, READPAST, ROWLOCK)
                    WHERE o.published_at IS NULL AND o.parked_at IS NULL
                      AND (o.source_search_id IS NULL OR NOT EXISTS (
                          SELECT 1 FROM radar.source_searches AS s
                          JOIN radar.sources AS src ON src.id = s.source_id
                          WHERE s.id = o.source_search_id
                            AND (SELECT COUNT(*) FROM radar.source_searches AS r WHERE r.source_id = src.id AND r.status = N'Running') >= src.max_concurrency))
                    ORDER BY o.created_at
                    """)
                .ToListAsync(cancellationToken)
            : db.OutboxMessages
                .FromSql($"SELECT TOP ({batchSize}) * FROM radar.outbox_messages WITH (UPDLOCK, READPAST, ROWLOCK) WHERE published_at IS NULL AND parked_at IS NULL ORDER BY created_at")
                .ToListAsync(cancellationToken);
}
