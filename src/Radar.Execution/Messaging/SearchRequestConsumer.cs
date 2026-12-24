using System.Text.Json;
using Confluent.Kafka;
using FvIntegrityAi.Chassis.Messaging.Kafka;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Radar.Contracts;

namespace Radar.Execution.Messaging;

/// <summary>
/// Reads <c>radar.search.requested.{profile}</c> for each profile of this worker, with the group
/// <c>radar-worker-{profile}</c> and several loops per profile, runs each search and publishes its outcome.
/// The offset is committed after the outcome is published; a message that cannot be read goes to the dead-letter topic.
/// </summary>
public sealed partial class SearchRequestConsumer(
    KafkaConsumerLoop loop,
    SearchExecutor executor,
    ISearchResultPublisher publisher,
    IOptions<WorkerOptions> options,
    ILogger<SearchRequestConsumer> logger) : BackgroundService
{
    public static string ConsumerGroup(ExecutionProfile profile) => $"radar-worker-{profile.ToString().ToLowerInvariant()}";

    /// <summary>Reads a request, or throws <see cref="MalformedMessageException"/> when it cannot be read.</summary>
    public static SearchRequestedMessage Read(string? json, string? eventType)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            MessageMetrics.Rejected(Topics.SearchRequestedPrefix, MessageCompatibility.Malformed);
            throw new MalformedMessageException("The search request is empty.");
        }

        SearchRequestedMessage message;
        try
        {
            message = ContractJson.Deserialize<SearchRequestedMessage>(json);
        }
        catch (JsonException exception)
        {
            MessageMetrics.Rejected(Topics.SearchRequestedPrefix, MessageCompatibility.Malformed);
            throw new MalformedMessageException($"The search request is not valid: {exception.Message}", exception);
        }

        if (MessageCompatibility.Check(eventType, EventTypes.SearchRequested, message.SchemaVersion, SearchRequestedMessage.CurrentSchemaVersion) is var (reason, text))
        {
            MessageMetrics.Rejected(Topics.SearchRequestedPrefix, reason);
            throw new MalformedMessageException(text);
        }

        return message;
    }

    internal async Task HandleAsync(ConsumeResult<string, string> record, CancellationToken cancellationToken)
    {
        var eventType = record.Message.Headers is { } headers && headers.TryGetLastBytes(EventTypes.EventTypeHeader, out var bytes) ? System.Text.Encoding.UTF8.GetString(bytes) : null;
        var request = Read(record.Message.Value, eventType);
        var outcome = await executor.ExecuteAsync(request, cancellationToken);
        await publisher.PublishAsync(outcome, cancellationToken);
    }

    protected override Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var settings = options.Value;
        var loops = new List<Task>();
        foreach (var profile in settings.ResolveProfiles())
        {
            var topic = Topics.SearchRequested(profile);
            var group = ConsumerGroup(profile);
            var consumers = settings.ConsumersFor(profile);
            for (var i = 0; i < consumers; i++)
            {
                loops.Add(Task.Run(() => loop.RunAsync(topic, group, HandleAsync, stoppingToken), stoppingToken));
            }

            LogListening(logger, topic, group, consumers);
        }

        return Task.WhenAll(loops);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Reading {Topic} as {Group} with {Consumers} consumer loop(s)")]
    private static partial void LogListening(ILogger logger, string topic, string group, int consumers);
}
