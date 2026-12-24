using Confluent.Kafka;
using Confluent.Kafka.Admin;
using FvIntegrityAi.Chassis.Messaging.Kafka;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Radar.Contracts;

namespace Radar.Execution.Messaging;

/// <summary>
/// Creates the topics this worker reads and writes, in case it starts before the API (the local broker does not create
/// topics on its own). A topic that already exists is left as it is; a broker that is down only leaves a log.
/// </summary>
public sealed partial class WorkerTopicsInitializer(
    IOptions<KafkaOptions> kafka,
    IOptions<WorkerOptions> worker,
    ILogger<WorkerTopicsInitializer> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        var names = worker.Value.ResolveProfiles().Select(Topics.SearchRequested).Append(Topics.SearchCompleted).Append(Topics.SearchFailed).ToList();
        var specifications = names
            .Select(name => KafkaTopicInitializer.ToSpecification(new KafkaTopicOptions { Name = name, Partitions = worker.Value.PartitionsPerTopic, ReplicationFactor = kafka.Value.ReplicationFactor }))
            .ToList();

        using var admin = new AdminClientBuilder(new AdminClientConfig { BootstrapServers = kafka.Value.BootstrapServers }).Build();
        try
        {
            await admin.CreateTopicsAsync(specifications, new CreateTopicsOptions { RequestTimeout = TimeSpan.FromSeconds(15) });
            LogCreated(logger, string.Join(", ", names));
        }
        catch (CreateTopicsException exception)
        {
            foreach (var report in exception.Results.Where(report => report.Error.Code is not ErrorCode.NoError and not ErrorCode.TopicAlreadyExists))
            {
                LogNotCreated(logger, report.Topic, report.Error.Reason);
            }
        }
        catch (KafkaException exception)
        {
            LogBrokerUnavailable(logger, exception, kafka.Value.BootstrapServers);
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    [LoggerMessage(Level = LogLevel.Information, Message = "Created Kafka topics {Topics}")]
    private static partial void LogCreated(ILogger logger, string topics);

    [LoggerMessage(Level = LogLevel.Error, Message = "Could not create Kafka topic {Topic}: {Reason}")]
    private static partial void LogNotCreated(ILogger logger, string topic, string reason);

    [LoggerMessage(Level = LogLevel.Error, Message = "Could not reach Kafka at {BootstrapServers} to create the topics")]
    private static partial void LogBrokerUnavailable(ILogger logger, Exception exception, string bootstrapServers);
}
