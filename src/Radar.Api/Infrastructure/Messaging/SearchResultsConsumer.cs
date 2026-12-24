using System.Text.Json;
using Confluent.Kafka;
using FvIntegrityAi.Chassis.Messaging.Kafka;
using Microsoft.Extensions.Options;
using Radar.Api.Results;
using Radar.Contracts;

namespace Radar.Api.Infrastructure.Messaging;

/// <summary>
/// Reads the results that the workers (C# and Python) publish in <c>radar.search.completed</c> and
/// <c>radar.search.failed</c> and saves them with <see cref="SearchResultsIngestor"/>.
/// </summary>
public sealed partial class SearchResultsConsumer(
    KafkaConsumerLoop loop,
    IServiceScopeFactory scopes,
    IOptions<KafkaOptions> kafka,
    ILogger<SearchResultsConsumer> logger) : BackgroundService
{
    /// <summary>Consumer group used when <c>Kafka:ConsumerGroup</c> is empty.</summary>
    public const string DefaultConsumerGroup = "radar-api";

    /// <summary>Reads a completed search; a message that cannot be read, or that is not v(N-1) or v(N), goes to the dead letters.</summary>
    /// <param name="json">The value of the Kafka message.</param>
    /// <param name="eventType">The <c>event-type</c> header of the message.</param>
    /// <returns>The message.</returns>
    public static SearchCompletedMessage ReadCompleted(string? json, string? eventType)
    {
        var message = Read<SearchCompletedMessage>(json, "completed search", Topics.SearchCompleted);
        EnsureAccepted(Topics.SearchCompleted, eventType, EventTypes.SearchCompleted, message.SchemaVersion, SearchCompletedMessage.CurrentSchemaVersion);
        return message;
    }

    /// <summary>Reads a failed search; a message that cannot be read, or that is not v(N-1) or v(N), goes to the dead letters.</summary>
    /// <param name="json">The value of the Kafka message.</param>
    /// <param name="eventType">The <c>event-type</c> header of the message.</param>
    /// <returns>The message.</returns>
    public static SearchFailedMessage ReadFailed(string? json, string? eventType)
    {
        var message = Read<SearchFailedMessage>(json, "failed search", Topics.SearchFailed);
        EnsureAccepted(Topics.SearchFailed, eventType, EventTypes.SearchFailed, message.SchemaVersion, SearchFailedMessage.CurrentSchemaVersion);
        return message;
    }
    /// <inheritdoc />
    protected override Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var group = string.IsNullOrWhiteSpace(kafka.Value.ConsumerGroup) ? DefaultConsumerGroup : kafka.Value.ConsumerGroup;
        LogListening(Topics.SearchCompleted, Topics.SearchFailed, group);
        return Task.WhenAll(
            Task.Run(() => loop.RunAsync(Topics.SearchCompleted, group, HandleCompletedAsync, stoppingToken), stoppingToken),
            Task.Run(() => loop.RunAsync(Topics.SearchFailed, group, HandleFailedAsync, stoppingToken), stoppingToken));
    }

    private static void EnsureAccepted(string topic, string? eventType, string expectedEventType, int schemaVersion, int current)
    {
        if (MessageCompatibility.Check(eventType, expectedEventType, schemaVersion, current) is not var (reason, text))
        {
            return;
        }

        MessageMetrics.Rejected(topic, reason);
        throw new MalformedMessageException(text);
    }

    private static T Read<T>(string? json, string what, string topic)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            MessageMetrics.Rejected(topic, MessageCompatibility.Malformed);
            throw new MalformedMessageException($"The {what} is empty.");
        }

        try
        {
            return ContractJson.Deserialize<T>(json);
        }
        catch (JsonException exception)
        {
            MessageMetrics.Rejected(topic, MessageCompatibility.Malformed);
            throw new MalformedMessageException($"The {what} is not valid: {exception.Message}", exception);
        }
    }

    private static string? EventType(ConsumeResult<string, string> record) =>
        record.Message.Headers is { } headers && headers.TryGetLastBytes(EventTypes.EventTypeHeader, out var bytes) ? System.Text.Encoding.UTF8.GetString(bytes) : null;

    private async Task HandleCompletedAsync(ConsumeResult<string, string> record, CancellationToken cancellationToken)
    {
        var message = ReadCompleted(record.Message.Value, EventType(record));
        await using var scope = scopes.CreateAsyncScope();
        var ingestor = scope.ServiceProvider.GetRequiredService<SearchResultsIngestor>();
        await ingestor.CompleteAsync(message, cancellationToken);
    }

    private async Task HandleFailedAsync(ConsumeResult<string, string> record, CancellationToken cancellationToken)
    {
        var message = ReadFailed(record.Message.Value, EventType(record));
        await using var scope = scopes.CreateAsyncScope();
        var ingestor = scope.ServiceProvider.GetRequiredService<SearchResultsIngestor>();
        await ingestor.FailAsync(message, cancellationToken);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Reading {CompletedTopic} and {FailedTopic} as {Group}")]
    private partial void LogListening(string completedTopic, string failedTopic, string group);
}
