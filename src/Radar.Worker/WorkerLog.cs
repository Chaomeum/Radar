namespace Radar.Worker;

/// <summary>Log messages of the startup of the worker.</summary>
internal static partial class WorkerLog
{
    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Messaging:Broker is '{Broker}': the worker reads no searches (set it to Kafka to run them)")]
    public static partial void WithoutKafka(ILogger logger, string broker);
}
