using Confluent.Kafka;
using Confluent.Kafka.Admin;
using FvIntegrityAi.Chassis.Messaging.Kafka;
using Microsoft.Extensions.Options;
using Radar.Contracts;

namespace Radar.Api.Infrastructure.Messaging;

/// <summary>Creates the Kafka topics of Radar when the API starts, so the relay can publish before any worker runs.</summary>
public sealed partial class ApiTopicsInitializer(IOptions<KafkaOptions> kafka, IOptions<OutboxOptions> outbox, ILogger<ApiTopicsInitializer> logger) : IHostedService
{
    /// <summary>Partitions a topic gets when <c>Radar:Outbox:TopicPartitions</c> is not set; the same as the workers create.</summary>
    public const int DefaultPartitions = 3;

    /// <inheritdoc />
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        var partitions = Math.Clamp(outbox.Value.TopicPartitions, 1, 64);
        var specifications = Topics.All
            .Select(name => KafkaTopicInitializer.ToSpecification(new KafkaTopicOptions { Name = name, Partitions = partitions, ReplicationFactor = kafka.Value.ReplicationFactor }))
            .ToList();
        using var admin = new AdminClientBuilder(new AdminClientConfig { BootstrapServers = kafka.Value.BootstrapServers }).Build();
        try
        {
            await admin.CreateTopicsAsync(specifications, new CreateTopicsOptions { RequestTimeout = TimeSpan.FromSeconds(15) });
            LogCreated(string.Join(", ", Topics.All));
        }
        catch (CreateTopicsException exception)
        {
            foreach (var report in exception.Results.Where(report => report.Error.Code is not ErrorCode.NoError and not ErrorCode.TopicAlreadyExists))
            {
                LogNotCreated(report.Topic, report.Error.Reason);
            }
        }
        catch (KafkaException exception)
        {
            LogBrokerUnavailable(exception, kafka.Value.BootstrapServers);
        }
    }

    /// <inheritdoc />
    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    [LoggerMessage(Level = LogLevel.Information, Message = "Created Kafka topics {Topics}")]
    private partial void LogCreated(string topics);

    [LoggerMessage(Level = LogLevel.Error, Message = "Could not create Kafka topic {Topic}: {Reason}")]
    private partial void LogNotCreated(string topic, string reason);

    [LoggerMessage(Level = LogLevel.Error, Message = "Could not reach Kafka at {BootstrapServers} to create the topics")]
    private partial void LogBrokerUnavailable(Exception exception, string bootstrapServers);
}
