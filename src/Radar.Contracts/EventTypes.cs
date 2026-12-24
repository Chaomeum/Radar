namespace Radar.Contracts;

/// <summary>
/// The <c>event-type</c> header of each Kafka record, with its schema version. The <c>event-id</c> header carries the message id.
/// The Python worker writes the same headers.
/// </summary>
public static class EventTypes
{
    public const string SearchRequested = "radar.search.requested.v1";
    public const string SearchCompleted = "radar.search.completed.v1";
    public const string SearchFailed = "radar.search.failed.v1";

    public const string EventIdHeader = "event-id";
    public const string EventTypeHeader = "event-type";
}
