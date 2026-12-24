using FvIntegrityAi.Chassis.Health;
using FvIntegrityAi.Chassis.Observability;
using FvIntegrityAi.Chassis.Persistence.Migrations;
using Radar.Api;
using Radar.Api.Infrastructure.Persistence;
using Serilog;

// Local development reads the secrets (the password of SQL Server, the secrets of the webhooks) from the .env of the
// repository, without overwriting the variables already set.
if (string.Equals(Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT"), Environments.Development, StringComparison.Ordinal))
{
    DotNetEnv.Env.NoClobber().TraversePath().Load();
}

LoggingConfiguration.UseBootstrapLogger();
try
{
    var builder = WebApplication.CreateBuilder(args);
    builder.AddRadarApi();

    var app = builder.Build();
    app.UseRadarApi();
    app.MigrateDatabase(RadarApiConfiguration.ConnectionName, typeof(Program).Assembly, RadarApiConfiguration.Schema);
    await app.SeedDevelopmentDataAsync();
    app.Services.GetRequiredService<StartupState>().MarkCompleted();

    await app.RunAsync();
    return 0;
}
catch (Exception exception) when (exception is not HostAbortedException)
{
    LoggingConfiguration.LogFatal(exception, "Radar API failed to start");
    return 1;
}
finally
{
    await Log.CloseAndFlushAsync();
}

/// <summary>Entry point; public so the integration tests can host the API.</summary>
public partial class Program;
