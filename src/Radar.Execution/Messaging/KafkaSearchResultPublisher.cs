using System.Text;
using Confluent.Kafka;
using FvIntegrityAi.Chassis.Messaging.Kafka;
using Microsoft.Extensions.Options;
using Radar.Contracts;

namespace Radar.Execution.Messaging;

/// <summary>
/// Publishes to <c>radar.search.completed</c> and <c>radar.search.failed</c>, keyed by search id, with the
/// <c>event-id</c>, <c>event-type</c> and <c>traceparent</c> headers.
/// </summary>
public sealed class KafkaSearchResultPublisher(IOptions<KafkaOptions> options) : ISearchResultPublisher, IDisposable
{
    private readonly IProducer<string, string> _producer = KafkaProducerFactory.Create(options);

    public Task PublishAsync(SearchOutcome outcome, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(outcome);
        if (outcome.Completed is { } completed)
        {
            return ProduceAsync(Topics.SearchCompleted, EventTypes.SearchCompleted, completed.SearchId, completed.MessageId, ContractJson.Serialize(completed), cancellationToken);
        }

        var failed = outcome.Failed!;
        return ProduceAsync(Topics.SearchFailed, EventTypes.SearchFailed, failed.SearchId, failed.MessageId, ContractJson.Serialize(failed), cancellationToken);
    }

    public void Dispose()
    {
        _producer.Flush(TimeSpan.FromSeconds(10));
        _producer.Dispose();
    }

    private async Task ProduceAsync(string topic, string eventType, Guid searchId, Guid messageId, string json, CancellationToken cancellationToken)
    {
        var key = searchId.ToString();
        using var span = MessagingTelemetry.StartSend(topic, messageId.ToString(), key, eventType, MessagingTelemetry.CaptureTraceParent());
        var headers = new Headers
        {
            { EventTypes.EventIdHeader, Encoding.UTF8.GetBytes(messageId.ToString()) },
            { EventTypes.EventTypeHeader, Encoding.UTF8.GetBytes(eventType) },
        };
        MessagingTelemetry.Inject(span, headers);
        await _producer.ProduceAsync(topic, new Message<string, string> { Key = key, Value = json, Headers = headers }, cancellationToken);
    }
}
