using FvIntegrityAi.Chassis.Messaging.Kafka;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Radar.Execution.Evidences;
using Radar.Execution.Messaging;
using Radar.Sources;

namespace Radar.Execution;

/// <summary>Registration of the executor of searches, the evidence store and the Kafka consumers of the worker.</summary>
public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers the C# scrapers, the executor of searches, the evidence store and, when <c>Messaging:Broker</c> is
    /// <c>Kafka</c>, the creation of the topics and the consumers of <c>radar.search.requested.{profile}</c>.
    /// </summary>
    public static IServiceCollection AddRadarExecution(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddRadarSources(configuration);
        services.AddKafkaConsumer(configuration);

        services.AddOptions<WorkerOptions>().Bind(configuration.GetSection(WorkerOptions.SectionName)).ValidateOnStart();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<WorkerOptions>, WorkerOptionsValidator>());
        services.AddOptions<DiagnosticsOptions>().Bind(configuration.GetSection(DiagnosticsOptions.SectionName));
        services.AddOptions<EvidenceStorageOptions>().Bind(configuration.GetSection(EvidenceStorageOptions.SectionName));

        services.TryAddSingleton<IEvidenceStore, BlobEvidenceStore>();
        services.TryAddSingleton<ISearchResultPublisher, KafkaSearchResultPublisher>();
        services.TryAddSingleton<SearchExecutor>();

        if (KafkaConfiguration.UsesKafka(configuration))
        {
            services.AddHostedService<WorkerTopicsInitializer>();
            services.AddHostedService<SearchRequestConsumer>();
        }

        return services;
    }

    private sealed class WorkerOptionsValidator : IValidateOptions<WorkerOptions>
    {
        public ValidateOptionsResult Validate(string? name, WorkerOptions options)
        {
            try
            {
                _ = options.ResolveProfiles();
                return ValidateOptionsResult.Success;
            }
            catch (InvalidOperationException exception)
            {
                return ValidateOptionsResult.Fail(exception.Message);
            }
        }
    }
}
