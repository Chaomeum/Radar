using System.Globalization;
using Radar.Api.Domain.Screening;
using Radar.Api.Infrastructure.Persistence;
using Radar.Contracts;

namespace Radar.Api.Screening;

/// <summary>How a search without an answer is closed, the same for the maintenance and for the relay.</summary>
public static class SearchExpiry
{
    /// <summary>The reason of a search that the relay did not publish because its request was past its deadline.</summary>
    public const string NotDispatched = "The search was not dispatched to a worker before its deadline.";

    /// <summary>The reason of a search whose worker did not answer in time.</summary>
    public static string NoAnswer(int minutes) =>
        string.Create(CultureInfo.InvariantCulture, $"The source did not answer within {minutes} minutes.");

    /// <summary>The reason of a search that waited in the outbox longer than the queue deadline.</summary>
    public static string Queued(int minutes) =>
        string.Create(CultureInfo.InvariantCulture, $"The search waited {minutes} minutes without being dispatched to a worker.");

    /// <summary>Marks the search Expired with the reason; the caller holds the lock of its screening and saves.</summary>
    public static void Expire(SourceSearch search, string reason, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(search);
        search.Status = SearchStatus.Expired;
        search.SourceResultId = null;
        search.ErrorCode = SearchErrorCodes.Expired;
        search.ErrorMessage = reason;
        search.CompletedAt = now;
    }
}
