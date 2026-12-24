using Radar.Api.Infrastructure.Persistence;

namespace Radar.Api.Infrastructure.Messaging;

/// <summary>
/// Strategy that decides which pending outbox messages the relay takes in a round and in which order it publishes them
/// (ADR 0011). <c>Radar:Outbox:DispatchPolicy</c> chooses it, so a policy is switched or rolled back without a deployment.
/// </summary>
public interface IOutboxDispatchPolicy
{
    /// <summary>
    /// Reads, holding them with <c>UPDLOCK, READPAST, ROWLOCK</c> until the transaction ends, up to
    /// <paramref name="batchSize"/> pending messages that no other relay holds, in the order to publish them.
    /// </summary>
    /// <param name="db">The context, inside the transaction of the round.</param>
    /// <param name="batchSize">Most messages to take.</param>
    /// <param name="enforceSourceConcurrency">Leave out the search messages of a source that already runs at its limit.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    Task<List<OutboxMessage>> TakeAsync(RadarDbContext db, int batchSize, bool enforceSourceConcurrency, CancellationToken cancellationToken);
}
