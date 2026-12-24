using Asp.Versioning;
using FvIntegrityAi.Chassis.Health;
using FvIntegrityAi.Chassis.Hosting;
using FvIntegrityAi.Chassis.Messaging.Kafka;
using FvIntegrityAi.Chassis.OpenApi;
using FvIntegrityAi.Chassis.Persistence;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Radar.Api.Admin;
using Radar.Api.Catalog;
using Radar.Api.Infrastructure.Evidences;
using Radar.Api.Infrastructure.Messaging;
using Radar.Api.Infrastructure.OpenApi;
using Radar.Api.Infrastructure.Persistence;
using Radar.Api.Infrastructure.RateLimiting;
using Radar.Api.Infrastructure.Security;
using Radar.Api.Infrastructure.Validation;
using Radar.Api.Notifications;
using Radar.Api.Results;
using Radar.Api.Screening;
using Radar.Api.Tenancy;

namespace Radar.Api;

/// <summary>
/// Wires the API on top of the chassis. It deviates from the standard modules on purpose: OpenAPI with versioning in the
/// URL (<c>/api/v1</c>, the contract of the consumers) instead of the <c>Api-Version</c> header, the roles of Radar
/// instead of the permissions of iHub AI (and so no cache), and a CORS policy of its own for the future portal.
/// </summary>
public static partial class RadarApiConfiguration
{
    /// <summary>Name of the connection string of the database <c>radar</c>.</summary>
    public const string ConnectionName = "Radar";

    /// <summary>The schema of every table, and of the journal of the migrations.</summary>
    public const string Schema = "radar";

    /// <summary>The CORS policy; it allows the origins of <c>Radar:Cors:AllowedOrigins</c> (none by default).</summary>
    public const string CorsPolicy = "radar";

    /// <summary>The origins that can call the API from a browser (the portal, later).</summary>
    public const string CorsOriginsKey = "Radar:Cors:AllowedOrigins";

    private const string BearerScheme = "Bearer";
    private const string ApiKeySelectorScheme = "RadarSelector";

    /// <summary>Registers the services of the API.</summary>
    /// <param name="builder">The builder of the application.</param>
    /// <returns>The same builder.</returns>
    public static WebApplicationBuilder AddRadarApi(this WebApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        var services = builder.Services;
        var configuration = builder.Configuration;
        var environment = builder.Environment;

        builder.AddChassis(chassis => chassis
            .Without(ChassisModule.OpenApi | ChassisModule.Permissions | ChassisModule.Caching)
            .WithMvc(mvc => mvc
                .AddMvcOptions(options =>
                {
                    options.Filters.Add<RequestContextFilter>();
                    options.Filters.Add<CreationRateLimitFilter>();
                    options.Filters.Add<EntityTagFilter>();
                })
                .ConfigureApiBehaviorOptions(options => options.InvalidModelStateResponseFactory = InvalidRequestResponse.Create)));

        AddAuthentication(services, configuration, environment);
        services.Configure<ProblemDetailsOptions>(options => options.CustomizeProblemDetails = context =>
        {
            context.ProblemDetails.Instance ??= context.HttpContext.Request.Path.Value;
            if (context.HttpContext.Features.Get<IExceptionHandlerFeature>()?.Error is FieldValidationException validation)
            {
                context.ProblemDetails.Extensions["errors"] = validation.Errors;
            }
        });
        AddVersionedOpenApi(services, configuration);
        AddCors(services, configuration);
        AddPersistence(services, configuration);
        AddApplication(services, configuration);
        AddMessaging(services, configuration, environment);
        return builder;
    }

    /// <summary>Builds the pipeline: CORS, the middlewares of the chassis, the controllers and Swagger.</summary>
    /// <param name="app">The application.</param>
    /// <returns>The same application.</returns>
    public static WebApplication UseRadarApi(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);
        app.UseCors(CorsPolicy);
        app.UseChassis();
        app.UseOpenApiDocumentation();
        if (!KafkaConfiguration.UsesKafka(app.Configuration))
        {
            LogWithoutKafka(app.Logger, KafkaConfiguration.BrokerSetting(app.Configuration));
        }

        return app;
    }

    /// <summary>Registers authentication: Entra ID (Bearer) or, only in the <c>Development</c> environment, the header handler; any other combination refuses to start.</summary>
    /// <param name="services">The services.</param>
    /// <param name="configuration">The configuration.</param>
    /// <param name="environment">The hosting environment.</param>
    internal static void AddAuthentication(IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
    {
        string baseScheme;
        AuthenticationBuilder authentication;
        if (configuration.GetValue<bool>("Jwt:Enabled"))
        {
            // The chassis registers the Bearer scheme (Entra ID); the roles and azp/appid of the token identify the application.
            baseScheme = BearerScheme;
            authentication = services.AddAuthentication(options => options.DefaultScheme = BearerScheme);
        }
        else if (environment.IsDevelopment())
        {
            baseScheme = DevelopmentAuthenticationHandler.SchemeName;
            authentication = services.AddAuthentication(options => options.DefaultScheme = DevelopmentAuthenticationHandler.SchemeName)
                .AddScheme<AuthenticationSchemeOptions, DevelopmentAuthenticationHandler>(DevelopmentAuthenticationHandler.SchemeName, configureOptions: null);
        }
        else
        {
            throw new InvalidOperationException(
                "Jwt:Enabled is false outside Development: anyone could call the API as any application. Configure Jwt (Entra ID).");
        }

        if (configuration.GetSection(ApiKeyOptions.SectionName).Get<ApiKeyOptions>()?.Enabled == true)
        {
            // X-Api-Key alone goes to the API-key scheme; everything else keeps its scheme. The validator refuses both headers together.
            authentication
                .AddScheme<AuthenticationSchemeOptions, ApiKeyAuthenticationHandler>(ApiKeyClaims.SchemeName, configureOptions: null)
                .AddPolicyScheme(ApiKeySelectorScheme, displayName: null, options => options.ForwardDefaultSelector = context =>
                    context.Request.Headers.ContainsKey(ApiKeyAuthenticationHandler.HeaderName) ? ApiKeyClaims.SchemeName : baseScheme);
            // Post-configured so that nothing the chassis sets for Bearer takes precedence over the selector.
            services.PostConfigure<AuthenticationOptions>(options =>
            {
                options.DefaultScheme = ApiKeySelectorScheme;
                options.DefaultAuthenticateScheme = ApiKeySelectorScheme;
                options.DefaultChallengeScheme = ApiKeySelectorScheme;
                options.DefaultForbidScheme = ApiKeySelectorScheme;
            });
        }

        services.AddAuthorization(options => options.AddRadarPolicies());
    }

    private static void AddVersionedOpenApi(IServiceCollection services, IConfiguration configuration)
    {
        services.AddApiVersioning(options =>
            {
                options.DefaultApiVersion = new ApiVersion(1, 0);
                options.ReportApiVersions = true;
                options.ApiVersionReader = new UrlSegmentApiVersionReader();
            })
            .AddMvc()
            .AddApiExplorer(options =>
            {
                options.GroupNameFormat = "'v'V";
                options.SubstituteApiVersionInUrl = true;
            })
            .AddOpenApi();

        services.AddSingleton<IOpenApiContributor, RadarHeadersContributor>();
        services.AddOpenApiDocumentation(configuration);

        // Registered after the chassis so it runs after the transformer that sets the title and the description.
        services.AddSingleton<IPostConfigureOptions<OpenApiOptions>, ErrorCatalogContributor>();
        services.AddSingleton<IPostConfigureOptions<OpenApiOptions>, SubjectTypeSchemaContributor>();
    }

    private static void AddCors(IServiceCollection services, IConfiguration configuration)
    {
        var origins = (configuration.GetSection(CorsOriginsKey).Get<string[]>() ?? [])
            .Where(origin => !string.IsNullOrWhiteSpace(origin))
            .Select(origin => origin.Trim().TrimEnd('/'))
            .ToArray();
        services.AddCors(options => options.AddPolicy(CorsPolicy, policy =>
        {
            if (origins.Length == 0)
            {
                return;
            }

            policy.WithOrigins(origins)
                .AllowAnyMethod()
                .AllowAnyHeader()
                .WithExposedHeaders("Location", ScreeningsController.IdempotencyReplayedHeader, "api-supported-versions");
        }));
    }

    private static void AddPersistence(IServiceCollection services, IConfiguration configuration)
    {
        services.AddScoped<RequestContext>();
        services.AddDbContext<RadarDbContext>(options => options.UseSqlServer(
            configuration.GetConnectionString(ConnectionName),
            sql => sql.EnableRetryOnFailure()));
        services.AddHealthChecks()
            .AddCheck<DatabaseHealthCheck<RadarDbContext>>("database", tags: [HealthCheckConfiguration.ReadyTag]);
    }

    internal static void AddApplication(IServiceCollection services, IConfiguration configuration)
    {
        services.TryAddSingleton(TimeProvider.System);

        services.AddScoped<ScreeningService>();
        services.AddScoped<PreviousResultFinder>();
        services.AddScoped<ScreeningQueries>();
        services.AddScoped<Reports.ScreeningReportService>();
        services.AddScoped<Suppliers.SupplierService>();
        services.AddScoped<Suppliers.SupplierImportService>();
        services.AddScoped<Suppliers.SupplierScreeningService>();
        services.AddScoped<ScreeningCancellation>();
        services.AddScoped<CatalogQueries>();
        services.AddScoped<TenantSourcesService>();
        services.AddScoped<SearchResultsIngestor>();
        services.AddScoped<TenantAdministration>();
        services.AddScoped<TenantLogoStore>();
        services.AddScoped<UserAdministration>();
        services.AddScoped<Microsoft.AspNetCore.Authentication.IClaimsTransformation, PortalUserClaimsTransformation>();
        services.AddScoped<ApplicationAdministration>();
        services.AddScoped<ApiKeyAdministration>();
        services.AddScoped<SourceAdministration>();
        services.AddScoped<SubjectTypeAliasAdministration>();
        services.AddSingleton<SubjectTypes.SubjectTypeAliasSnapshot>();
        services.AddSingleton<SubjectTypes.SubjectTypeAliasRefresher>();
        services.AddHostedService(provider => provider.GetRequiredService<SubjectTypes.SubjectTypeAliasRefresher>());
        services.AddSingleton<IConfigureOptions<Microsoft.AspNetCore.Mvc.JsonOptions>, SubjectTypes.SubjectTypeJsonOptionsSetup>();
        services.AddScoped<SourceEndpoints>();
        services.AddScoped<SourceChanges>();
        services.AddScoped<ExecutionAdministration>();
        services.AddScoped<DeliveryAdministration>();
        services.AddScoped<NotificationAdministration>();

        services.AddOptions<RateLimitingOptions>().Bind(configuration.GetSection(RateLimitingOptions.SectionName));
        services.AddSingleton<CreationRateLimiter>();
        services.AddOptions<OutboxOptions>().Bind(configuration.GetSection(OutboxOptions.SectionName));
        services.AddOptions<Suppliers.SupplierOptions>().Bind(configuration.GetSection(Suppliers.SupplierOptions.SectionName));
        services.AddOptions<MaintenanceOptions>().Bind(configuration.GetSection(MaintenanceOptions.SectionName));
        services.AddOptions<PreviousResultOptions>().Bind(configuration.GetSection(PreviousResultOptions.SectionName));
        services.AddOptions<PipelineMonitorOptions>().Bind(configuration.GetSection(PipelineMonitorOptions.SectionName));
        services.AddOptions<WebhookOptions>().Bind(configuration.GetSection(WebhookOptions.SectionName));
        services.AddOptions<Email.EmailOptions>().Bind(configuration.GetSection(Email.EmailOptions.SectionName));
        services.AddHttpClient(Email.SendGridEmailSender.HttpClientName, (serviceProvider, client) =>
            client.Timeout = TimeSpan.FromSeconds(Math.Clamp(serviceProvider.GetRequiredService<IOptions<Email.EmailOptions>>().Value.TimeoutSeconds, 1, 120)));
        services.AddScoped<Email.IEmailSender>(serviceProvider =>
            string.Equals(serviceProvider.GetRequiredService<IOptions<Email.EmailOptions>>().Value.Provider, Email.EmailOptions.SendGridProvider, StringComparison.OrdinalIgnoreCase)
                ? ActivatorUtilities.CreateInstance<Email.SendGridEmailSender>(serviceProvider)
                : ActivatorUtilities.CreateInstance<Email.FileEmailSender>(serviceProvider));
        services.AddOptions<EvidenceStorageOptions>().Bind(configuration.GetSection(EvidenceStorageOptions.SectionName));

        services.AddSingleton<IEvidenceReader, BlobEvidenceReader>();

        services.AddHostedService<MaintenanceService>();
        services.AddScoped<Monitoring.MonitoringScheduleService>();
        services.AddScoped<Monitoring.MonitoringSettingsService>();
        services.AddScoped<Email.EmailTestService>();
        services.AddScoped<Email.UserEmailNotifier>();
        services.AddSingleton<Email.IEmailTemplate<Email.UserInvited>, Email.UserInvitedEmailTemplate>();
        services.AddSingleton<Email.IEmailTemplate<Email.UserFirstSignedIn>, Email.UserFirstSignedInEmailTemplate>();
        services.AddScoped<Monitoring.MonitoringService>();
        services.AddScoped<Monitoring.MonitoringRunStarter>();
        services.AddScoped<Monitoring.MonitoringRunFinalizer>();
        services.AddScoped<Monitoring.NotificationService>();
        services.AddScoped<Dashboard.DashboardService>();
        services.AddScoped<Monitoring.INotificationChannel, Monitoring.InAppNotificationChannel>();
        services.AddScoped<Monitoring.INotificationChannel, Monitoring.WebhookNotificationChannel>();
        services.AddScoped<Monitoring.INotificationChannel, Email.EmailNotificationChannel>();
        services.AddOptions<Monitoring.MonitoringOptions>().Bind(configuration.GetSection(Monitoring.MonitoringOptions.SectionName));
        services.AddSingleton<Monitoring.MonitoringLaunchSignal>();
        services.AddHostedService<Monitoring.MonitoringScheduler>();
        services.AddHostedService<PipelineMonitor>();
        services.AddHostedService<WebhookDispatcher>();
        services.AddHostedService<Email.EmailDispatcher>();

        // Webhooks never follow redirects and only connect to the public addresses the host resolved to (WebhookConnector):
        // the URL was validated when an EY admin set it, but a redirect or a DNS change would skip that check.
        services.AddHttpClient(WebhookDispatcher.HttpClientName)
            .ConfigurePrimaryHttpMessageHandler(serviceProvider =>
                new WebhookConnector(serviceProvider.GetRequiredService<IOptions<WebhookOptions>>().Value.AllowLocalReceivers).CreateHandler());
    }

    /// <summary>Configuration key that switches the consumer of the workers' results on or off (default on), so another instance can run it.</summary>
    internal const string ResultsConsumerSwitch = "Radar:Results:ConsumerEnabled";

    internal static void AddMessaging(IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
    {
        if (KafkaConfiguration.UsesKafka(configuration))
        {
            services.AddKafkaConsumer(configuration);
            services.AddHostedService<ApiTopicsInitializer>();
            services.AddHostedService<OutboxRelay>();
            if (configuration.GetValue(ResultsConsumerSwitch, true))
            {
                services.AddHostedService<SearchResultsConsumer>();
            }

            return;
        }

        if (!environment.IsDevelopment())
        {
            throw new InvalidOperationException(
                $"Messaging:Broker is '{KafkaConfiguration.BrokerSetting(configuration)}' outside Development: the searches would never reach the workers. Use Kafka.");
        }
    }

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Messaging:Broker is '{Broker}': the searches stay in the outbox and no worker runs them (only for tests and local work without Kafka)")]
    private static partial void LogWithoutKafka(ILogger logger, string broker);
}
