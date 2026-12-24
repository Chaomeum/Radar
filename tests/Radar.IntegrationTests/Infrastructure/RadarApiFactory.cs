using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Radar.Api.Infrastructure.Evidences;

namespace Radar.IntegrationTests.Infrastructure;

/// <summary>Hosts the real API in memory against a SQL Server container; without Kafka, so the searches stay in the outbox.</summary>
public sealed class RadarApiFactory(string connectionString, bool apiKeysEnabled = false) : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.UseEnvironment("Development");
        builder.UseSetting("Radar:ApiKeys:Enabled", apiKeysEnabled ? "true" : "false");
        builder.UseSetting("ConnectionStrings:Radar", connectionString);
        builder.UseSetting("Messaging:Broker", "None");
        builder.UseSetting("Database:MigrateOnStartup", "true");
        // The tests drive the monitoring rounds themselves so the hosted scheduler does not race them.
        builder.UseSetting("Radar:Monitoring:Enabled", "false");
        builder.ConfigureTestServices(services => services.AddSingleton<IEvidenceReader, FakeEvidenceReader>());
    }
}
