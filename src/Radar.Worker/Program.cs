using FvIntegrityAi.Chassis.Health;
using FvIntegrityAi.Chassis.Hosting;
using FvIntegrityAi.Chassis.Messaging.Kafka;
using FvIntegrityAi.Chassis.Observability;
using Radar.Execution;
using Radar.Worker;
using Serilog;

// Local development reads the settings of the .env of the repository, without overwriting the variables already set.
if (string.Equals(Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT"), Environments.Development, StringComparison.Ordinal))
{
    DotNetEnv.Env.NoClobber().TraversePath().Load();
}

LoggingConfiguration.UseBootstrapLogger();
try
{
    var builder = WebApplication.CreateBuilder(args);

    // The worker only serves the health probes; it has no API, no users and no database.
    builder.AddChassis(chassis => chassis.Only(ChassisModule.Observability | ChassisModule.ErrorHandling | ChassisModule.Health));
    builder.Services.AddRadarExecution(builder.Configuration);

    var app = builder.Build();
    app.UseChassis();
    if (!KafkaConfiguration.UsesKafka(app.Configuration))
    {
        WorkerLog.WithoutKafka(app.Logger, KafkaConfiguration.BrokerSetting(app.Configuration));
    }

    app.Services.GetRequiredService<StartupState>().MarkCompleted();
    await app.RunAsync();
    return 0;
}
catch (Exception exception) when (exception is not HostAbortedException)
{
    LoggingConfiguration.LogFatal(exception, "Radar worker failed to start");
    return 1;
}
finally
{
    await Log.CloseAndFlushAsync();
}
