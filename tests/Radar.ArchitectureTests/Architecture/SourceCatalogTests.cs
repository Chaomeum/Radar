using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Radar.ArchitectureTests.Support;
using Radar.Contracts;
using Radar.Sources;

namespace Radar.ArchitectureTests.Architecture;

/// <summary>
/// The catalog of the database and the scrapers of the .NET worker agree: every source the worker consumes (Http or Browser) has its scraper, and a source of the Python worker
/// has none, so it is never searched twice.
/// </summary>
public sealed class SourceCatalogTests
{
    private static readonly string[] DotNetProfiles = [nameof(ExecutionProfile.Http), nameof(ExecutionProfile.Browser)];

    private static async Task<IReadOnlyCollection<string>> ScraperCodesAsync()
    {
        var services = new ServiceCollection().AddLogging().AddRadarSources(new ConfigurationBuilder().Build());
        await using var provider = services.BuildServiceProvider();
        return provider.GetRequiredService<SourceScraperRegistry>().Codes.ToList();
    }

    [Fact]
    public void every_source_of_the_catalog_has_a_known_profile()
    {
        var sources = MigrationScripts.Sources();

        Assert.NotEmpty(sources);
        Codebase.AssertNone(
            sources.Where(source => !Enum.TryParse<ExecutionProfile>(source.ExecutionProfile, ignoreCase: false, out _)).Select(source => $"{source.Code}: {source.ExecutionProfile}"),
            "the execution_profile of a source is one of ExecutionProfile: it is the suffix of its topic");
    }

    [Fact]
    public async Task the_sources_of_the_dotnet_worker_are_exactly_its_scrapers()
    {
        var catalog = MigrationScripts.Sources().Where(source => DotNetProfiles.Contains(source.ExecutionProfile)).Select(source => source.Code).ToHashSet(StringComparer.Ordinal);
        var scrapers = (await ScraperCodesAsync()).ToHashSet(StringComparer.Ordinal);

        Assert.NotEmpty(catalog);
        Codebase.AssertNone(catalog.Except(scrapers).Order(StringComparer.Ordinal), "these sources of the catalog have no scraper and their searches would wait until they time out");
        Codebase.AssertNone(scrapers.Except(catalog).Order(StringComparer.Ordinal), "these scrapers are not in the catalog, or the catalog sends them to another worker");
    }

    [Fact]
    public async Task a_source_of_the_python_worker_has_no_scraper_in_dotnet()
    {
        var python = MigrationScripts.Sources().Where(source => source.ExecutionProfile == nameof(ExecutionProfile.Python)).Select(source => source.Code);
        var scrapers = await ScraperCodesAsync();

        Codebase.AssertNone(python.Where(scrapers.Contains), "a source of the Python worker is searched there only");
    }

    [Fact]
    public void an_active_source_runs_in_a_profile_with_a_deployed_consumer()
    {
        var active = MigrationScripts.ActiveSourceCodes();
        var sources = MigrationScripts.Sources().Where(source => active.Contains(source.Code)).ToList();

        Assert.NotEmpty(sources);
        Codebase.AssertNone(
            sources.Where(source => !DotNetProfiles.Contains(source.ExecutionProfile)).Select(source => $"{source.Code}: {source.ExecutionProfile}"),
            "an active source needs a deployed consumer for its profile, or its searches wait until they expire: deactivate it until its worker is deployed (WP-08)");
    }
}
