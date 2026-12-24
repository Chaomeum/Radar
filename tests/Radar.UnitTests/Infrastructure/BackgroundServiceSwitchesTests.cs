using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Radar.Api;
using Radar.Api.Infrastructure.Messaging;
using Radar.Api.Notifications;
using Radar.Api.Screening;

namespace Radar.UnitTests.Infrastructure;

/// <summary>ARCH-008: each background service of the API can be switched off by configuration, so it can run in another instance.</summary>
public sealed class BackgroundServiceSwitchesTests
{
    [Fact]
    public void every_background_service_runs_by_default()
    {
        var hosted = HostedServices(new Dictionary<string, string?>());

        Assert.Contains(typeof(OutboxRelay), hosted);
        Assert.Contains(typeof(SearchResultsConsumer), hosted);
        Assert.Contains(typeof(MaintenanceService), hosted);
        Assert.Contains(typeof(WebhookDispatcher), hosted);
    }

    [Fact]
    public void the_results_consumer_can_be_switched_off_without_touching_the_others()
    {
        var hosted = HostedServices(new Dictionary<string, string?> { [RadarApiConfiguration.ResultsConsumerSwitch] = "false" });

        Assert.DoesNotContain(typeof(SearchResultsConsumer), hosted);
        Assert.Contains(typeof(OutboxRelay), hosted);
        Assert.Contains(typeof(MaintenanceService), hosted);
    }

    private static List<Type> HostedServices(Dictionary<string, string?> settings)
    {
        settings["Messaging:Broker"] = "Kafka";
        settings["Kafka:BootstrapServers"] = "localhost:9092";
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        var services = new ServiceCollection();
        RadarApiConfiguration.AddApplication(services, configuration);
        RadarApiConfiguration.AddMessaging(services, configuration, new TestEnvironment());
        return [.. services.Where(service => service.ServiceType == typeof(IHostedService)).Select(service => service.ImplementationType!)];
    }

    private sealed class TestEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = Environments.Production;

        public string ApplicationName { get; set; } = "Radar.Tests";

        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;

        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
