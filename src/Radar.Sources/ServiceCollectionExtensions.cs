using System.Net;
using Azure.Core;
using Azure.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Radar.Sources.AdverseMedia;
using Radar.Sources.Browser;
using Radar.Sources.Classification;
using Radar.Sources.Peru;
using Radar.Sources.Sanctions;
using Radar.Sources.Web;

namespace Radar.Sources;

/// <summary>Registration of the C# scrapers, the browser and the risk classifier.</summary>
public static class ServiceCollectionExtensions
{
    public const string FtoListUrl = "https://www.state.gov/foreign-terrorist-organizations/";

    /// <summary>Browser-like User-Agent; some public sites reject the default one of .NET.</summary>
    public const string DefaultUserAgent =
        "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/140.0.0.0 Safari/537.36";

    /// <summary>
    /// Registers the C# scrapers (OFAC, ONU, SUNAT and AM), the browser and the risk classifier.
    /// The Azure AI Foundry classifier is used only when <c>Radar:Classification:Foundry:Endpoint</c> is set;
    /// otherwise the taxonomy classifier is.
    /// </summary>
    public static IServiceCollection AddRadarSources(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        services.TryAddSingleton(TimeProvider.System);

        var userAgent = configuration["Radar:Sources:UserAgent"] ?? DefaultUserAgent;
        var sourcesClient = services
            .AddHttpClient(SourceHttp.ClientName, client =>
            {
                client.Timeout = TimeSpan.FromSeconds(100);
                client.DefaultRequestHeaders.UserAgent.TryParseAdd(userAgent);
                client.DefaultRequestHeaders.AcceptLanguage.TryParseAdd("es-PE,es;q=0.9,en;q=0.8");
            })
            .ConfigurePrimaryHttpMessageHandler(SourceHttp.CreateHandler);
        AddNewsThrottling(services, configuration, sourcesClient);

        services.AddOptions<BrowserOptions>().Bind(configuration.GetSection(BrowserOptions.SectionName));
        services.TryAddSingleton<IBrowserProvider, PlaywrightBrowserProvider>();

        services
            .AddHttpClient(SafeWebFetcher.HttpClientName, client =>
            {
                client.Timeout = TimeSpan.FromSeconds(15);
                client.DefaultRequestHeaders.UserAgent.TryParseAdd(userAgent);
                client.DefaultRequestHeaders.Accept.ParseAdd("text/html,application/xhtml+xml;q=0.9,*/*;q=0.8");
                client.DefaultRequestHeaders.AcceptLanguage.TryParseAdd("es-PE,es;q=0.9,en;q=0.8");
            })
            .ConfigurePrimaryHttpMessageHandler(SafeWebFetcher.CreateHandler);
        services.TryAddSingleton<SafeWebFetcher>();
        services.TryAddSingleton<GoogleNewsUrlResolver>();

        AddRiskClassifier(services, configuration);

        services.AddSingleton<ISourceScraper, OfacScraper>();
        services.AddSingleton<ISourceScraper, UnScraper>();
        services.AddSingleton<ISourceScraper, EuScraper>();
        services.AddSingleton<ISourceScraper, EuTerroristScraper>();
        services.AddSingleton<ISourceScraper, WorldBankDebarredScraper>();
        AddSecFeed(services, SecEnforcementScraper.EnforcementCode, "SEC - Enforcement releases", null);
        AddSecFeed(services, SecEnforcementScraper.FcpaCode, "SEC - Foreign Corrupt Practices Act enforcement", "Foreign Corrupt Practices");
        services.AddSingleton<ISourceScraper, UnCommitteesScraper>();
        services.AddSingleton<ISourceScraper>(provider => new FatfScraper(provider.GetRequiredService<TimeProvider>()));
        services.AddSingleton<ISourceScraper>(provider => new FinraScraper(provider.GetRequiredService<IHttpClientFactory>(), provider.GetRequiredService<TimeProvider>()));
        services.AddSingleton<ISourceScraper>(provider => new PcaobScraper(provider.GetRequiredService<IHttpClientFactory>(), provider.GetRequiredService<TimeProvider>()));
        services.AddSingleton<ISourceScraper, VendataScraper>();
        services.AddSingleton<ISourceScraper>(provider => new GacetaBoliviaScraper(provider.GetRequiredService<IHttpClientFactory>(), provider.GetRequiredService<TimeProvider>()));
        services.AddSingleton<ISourceScraper>(provider => new GacetaPanamaScraper(provider.GetRequiredService<IBrowserProvider>(), provider.GetRequiredService<TimeProvider>()));
        services.AddSingleton<ISourceScraper>(provider => new DeaScraper(provider.GetRequiredService<IBrowserProvider>(), provider.GetRequiredService<TimeProvider>()));
        services.AddSingleton<ISourceScraper>(provider => new TelScraper(
            provider.GetRequiredService<IBrowserProvider>(),
            provider.GetRequiredService<IHttpClientFactory>(),
            provider.GetRequiredService<TimeProvider>(),
            provider.GetRequiredService<ILoggerFactory>().CreateLogger<TelScraper>()));
        services.AddSingleton<ISourceScraper>(provider => new LavaJatoScraper(
            provider.GetRequiredService<IHttpClientFactory>(),
            provider.GetRequiredService<TimeProvider>(),
            provider.GetRequiredService<ILoggerFactory>().CreateLogger<LavaJatoScraper>()));
        foreach (var dataset in new[] { ArgentinaAnticorruptionScraper.Gifts, ArgentinaAnticorruptionScraper.Trips })
        {
            services.AddSingleton<ISourceScraper>(provider => new ArgentinaAnticorruptionScraper(
                dataset,
                provider.GetRequiredService<IHttpClientFactory>(),
                provider.GetRequiredService<TimeProvider>(),
                provider.GetRequiredService<ILoggerFactory>().CreateLogger<ArgentinaAnticorruptionScraper>()));
        }
        AddPanamaCompra(services, "PANAMULTA", "Panamá Compra - Fined contractors", PanamaCompraScraper.DefaultFinedUrl);
        AddPanamaCompra(services, "PANAINHAB", "Panamá Compra - Disabled contractors", PanamaCompraScraper.DefaultDisabledUrl);
        AddOfacSlice(services, "DIE", "State Department - Designated individuals and entities (terrorism)", ["SDGT"]);
        AddTableList(services, "FTO", "State Department - Designated Foreign Terrorist Organizations", 0);
        AddTableList(services, "FTODELIST", "State Department - Delisted Foreign Terrorist Organizations", 1);
        services.AddSingleton<ISourceScraper, UkScraper>();
        services.AddSingleton<ISourceScraper, BisScraper>();
        services.AddSingleton<ISourceScraper, FrScraper>();
        services.AddSingleton<ISourceScraper, OefaScraper>();
        services.AddSingleton<ISourceScraper, IdbScraper>();
        services.AddSingleton<ISourceScraper, Colombia.SecopScraper>();
        services.AddSingleton<ISourceScraper, CaScraper>();
        services.AddSingleton<ISourceScraper, FbiScraper>();
        foreach (var dataset in Colombia.SocrataDatasets.All)
        {
            services.AddSingleton<ISourceScraper>(provider => new Colombia.SocrataScraper(
                dataset,
                provider.GetRequiredService<IHttpClientFactory>(),
                provider.GetRequiredService<TimeProvider>()));
        }
        services.AddSingleton<ISourceScraper, Offshore.OffshoreLeaksScraper>();
        AddConsolidatedScreeningLists(services);
        services.AddSingleton<ISourceScraper, SunatScraper>();
        services.AddSingleton<ISourceScraper, SunatDebtScraper>();
        services.AddSingleton<ISourceScraper, SmvScraper>();
        foreach (var (code, name, fileKey) in new[]
        {
            (ContraloriaScraper.Law29622Code, "Contralor\u00eda - Sanctions Law 29622", "l29622"),
            (ContraloriaScraper.Law31288Code, "Contralor\u00eda - Sanctions Law 31288", "l31288"),
        })
        {
            services.AddSingleton<ISourceScraper>(provider => new ContraloriaScraper(
                code,
                name,
                fileKey,
                provider.GetRequiredService<IHttpClientFactory>(),
                provider.GetRequiredService<TimeProvider>(),
                provider.GetRequiredService<ILogger<ContraloriaScraper>>()));
        }
        foreach (var code in new[] { Peru.IndecopiScraper.ComplaintsCode, Peru.IndecopiScraper.FinesCode })
        {
            services.AddSingleton<ISourceScraper>(provider => new Peru.IndecopiScraper(
                code,
                provider.GetRequiredService<IHttpClientFactory>(),
                provider.GetRequiredService<TimeProvider>()));
        }
        foreach (var code in new[] { Peru.SeaceScraper.RegistrationsCode, Peru.SeaceScraper.ProcessesCode })
        {
            services.AddSingleton<ISourceScraper>(provider => new Peru.SeaceScraper(
                code,
                provider.GetRequiredService<IHttpClientFactory>(),
                provider.GetRequiredService<TimeProvider>()));
        }
        foreach (var view in new[] { Peru.OsceView.Profile, Peru.OsceView.Contracts })
        {
            services.AddSingleton<ISourceScraper>(provider => new Peru.OsceScraper(
                view,
                provider.GetRequiredService<IHttpClientFactory>(),
                provider.GetRequiredService<TimeProvider>()));
        }
        services.AddSingleton<ISourceScraper, AdverseMediaScraper>();
        services.AddSingleton<ISourceScraper, GobPeScraper>();
        services.TryAddSingleton<SourceScraperRegistry>();
        return services;
    }

    private static void AddConsolidatedScreeningLists(IServiceCollection services)
    {
        services.AddSingleton<CslFeed>();
        (string Code, string Name, string Prefix)[] lists =
        [
            ("ACN", "Nonproliferation Sanctions (US State Department)", "Nonproliferation Sanctions"),
            ("ITAR", "ITAR Debarred (DTC, US State Department)", "ITAR Debarred"),
            ("EL", "Entity List (BIS, US)", "Entity List"),
            ("UVL", "Unverified List (BIS, US)", "Unverified List"),
            ("MEU", "Military End User List (BIS, US)", "Military End User"),
            ("SSI", "Sectoral Sanctions Identifications (OFAC, US)", "Sectoral Sanctions"),
            ("CMIC", "Non-SDN Chinese Military-Industrial Complex (OFAC, US)", "Non-SDN Chinese"),
            ("PLC", "Palestinian Legislative Council (OFAC, US)", "Palestinian Legislative"),
            ("NSMBS", "Non-SDN Menu-Based Sanctions (OFAC, US)", "Non-SDN Menu-Based"),
        ];
        foreach (var (code, name, prefix) in lists)
        {
            services.AddSingleton<ISourceScraper>(provider => new CslScraper(
                code,
                name,
                prefix,
                provider.GetRequiredService<CslFeed>(),
                provider.GetRequiredService<IHttpClientFactory>(),
                provider.GetRequiredService<TimeProvider>(),
                provider.GetRequiredService<ILoggerFactory>().CreateLogger<CslScraper>()));
        }
    }

    private static void AddOfacSlice(IServiceCollection services, string code, string listName, string[] programs) =>
        services.AddSingleton<ISourceScraper>(provider => new OfacProgramScraper(
            code,
            listName,
            programs,
            provider.GetRequiredService<IHttpClientFactory>(),
            provider.GetRequiredService<TimeProvider>(),
            provider.GetRequiredService<ILoggerFactory>().CreateLogger<OfacProgramScraper>()));

    private static void AddSecFeed(IServiceCollection services, string code, string listName, string? keyword) =>
        services.AddSingleton<ISourceScraper>(provider => new SecEnforcementScraper(
            code,
            listName,
            keyword,
            provider.GetRequiredService<IHttpClientFactory>(),
            provider.GetRequiredService<TimeProvider>(),
            provider.GetRequiredService<ILoggerFactory>().CreateLogger<SecEnforcementScraper>()));

    private static void AddTableList(IServiceCollection services, string code, string listName, int tableIndex) =>
        services.AddSingleton<ISourceScraper>(provider => new HtmlTableListScraper(
            code,
            listName,
            code == "FTO" || code == "FTODELIST" ? FtoListUrl : string.Empty,
            tableIndex,
            provider.GetRequiredService<IHttpClientFactory>(),
            provider.GetRequiredService<TimeProvider>(),
            provider.GetRequiredService<ILoggerFactory>().CreateLogger<HtmlTableListScraper>()));

    private static void AddPanamaCompra(IServiceCollection services, string code, string listName, string listUrl) =>
        services.AddSingleton<ISourceScraper>(provider => new PanamaCompraScraper(
            code,
            listName,
            listUrl,
            provider.GetRequiredService<IHttpClientFactory>(),
            provider.GetRequiredService<TimeProvider>(),
            provider.GetRequiredService<ILoggerFactory>().CreateLogger<PanamaCompraScraper>()));

    /// <summary>The pace and circuit breaker of the news providers, only when <c>Radar:Sources:NewsThrottling:Enabled</c> is on.</summary>
    private static void AddNewsThrottling(IServiceCollection services, IConfiguration configuration, IHttpClientBuilder sourcesClient)
    {
        var section = configuration.GetSection(NewsThrottlingOptions.SectionName);
        services.AddOptions<NewsThrottlingOptions>().Bind(section);
        if (!(section.Get<NewsThrottlingOptions>()?.Enabled ?? false))
        {
            return;
        }

        services.TryAddSingleton<NewsProviderGate>();
        services.TryAddTransient<NewsThrottlingHandler>();
        sourcesClient.AddHttpMessageHandler<NewsThrottlingHandler>();
    }

    private static void AddRiskClassifier(IServiceCollection services, IConfiguration configuration)
    {
        var section = configuration.GetSection(FoundryClassifierOptions.SectionName);
        services.AddOptions<FoundryClassifierOptions>().Bind(section);
        services.TryAddSingleton<TaxonomyRiskClassifier>();

        var foundry = section.Get<FoundryClassifierOptions>() ?? new FoundryClassifierOptions();
        if (!foundry.IsEnabled)
        {
            services.TryAddSingleton<IRiskClassifier>(provider => provider.GetRequiredService<TaxonomyRiskClassifier>());
            return;
        }

        // Validates the endpoint at startup instead of on the first article.
        _ = FoundryRiskClassifier.ResponsesUri(foundry.Endpoint);

        // Locally: az login (Azure CLI) or the EY account in Visual Studio; in Azure: the managed identity.
        services.TryAddSingleton<TokenCredential>(_ => new DefaultAzureCredential());
        services.AddHttpClient(FoundryRiskClassifier.HttpClientName, client => client.Timeout = TimeSpan.FromMinutes(6));
        services.TryAddSingleton<IRiskClassifier, FoundryRiskClassifier>();
    }
}

