namespace Radar.Api.Infrastructure.Messaging;

/// <summary>The policies that decide which pending outbox messages the relay publishes in a round (<c>Radar:Outbox:DispatchPolicy</c>).</summary>
public enum OutboxDispatchMode
{
    /// <summary>By creation time, whatever the class of the search: the behaviour before ADR 0011.</summary>
    Fifo,

    /// <summary>Interactive searches first, with a share of each batch kept for the bulk ones (ADR 0011, step 2).</summary>
    Priority,

    /// <summary>
    /// As <see cref="Priority"/>, and within each class the tenants take turns, so one tenant's run does not hold back
    /// another's searches (ADR 0011, step 3).
    /// </summary>
    PriorityFair,
}
