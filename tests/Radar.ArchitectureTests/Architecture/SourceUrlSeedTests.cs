using System.Text.RegularExpressions;
using Radar.ArchitectureTests.Support;
using Radar.Sources;

namespace Radar.ArchitectureTests.Architecture;

/// <summary>
/// Every address a scraper fetches lives in <c>radar.sources.settings</c>: the seed migration carries the same defaults the scrapers fall back to,
/// and a scraper cannot read an address setting that the migration does not seed.
/// </summary>
public sealed partial class SourceUrlSeedTests
{
    private const string SeedMigration = ".Db.Migration.V20261222090000__seed_source_urls.sql";

    private static IReadOnlyList<(string Code, string Key, string Value)> Seeded()
    {
        var name = MigrationScripts.Names.Single(resource => resource.EndsWith(SeedMigration, StringComparison.Ordinal));
        var rows = SeedRow().Matches(MigrationScripts.Read(name))
            .Select(row => (row.Groups["code"].Value, row.Groups["key"].Value, row.Groups["value"].Value))
            .ToList();
        Assert.NotEmpty(rows);
        return rows;
    }

    [Fact]
    public void the_seed_migration_carries_the_default_address_of_every_scraper()
    {
        var expected = SourceUrlDefaults.All.Select(url => (url.Code, url.Key, url.Value)).Order().ToList();

        Assert.Equal(expected, Seeded().Order().ToList());
    }

    [Fact]
    public void the_seed_migration_only_names_sources_of_the_catalog()
    {
        var catalog = MigrationScripts.Sources().Select(source => source.Code).ToHashSet(StringComparer.Ordinal);

        var unknown = Seeded().Select(row => row.Code).Distinct().Where(code => !catalog.Contains(code)).ToList();

        Assert.True(unknown.Count == 0, $"The seed migration names sources that no migration inserts: {string.Join(", ", unknown)}");
    }

    [Fact]
    public void every_address_setting_a_scraper_reads_is_seeded()
    {
        var root = SourceFiles.RepositoryRoot();
        var seededKeys = Seeded().Select(row => row.Key).ToHashSet(StringComparer.Ordinal);

        var missing = SourceFiles.InSource(root)
            .Where(file => SourceFiles.Relative(root, file).StartsWith("src/Radar.Sources/", StringComparison.Ordinal))
            .SelectMany(file => AddressSetting().Matches(File.ReadAllText(file)).Select(match => (File: SourceFiles.Relative(root, file), Key: match.Groups["key"].Value)))
            .Where(read => !seededKeys.Contains(read.Key))
            .Select(read => $"{read.File}: {read.Key}")
            .Distinct()
            .ToList();

        Assert.True(missing.Count == 0, $"A scraper reads an address setting that the seed migration does not carry:{Environment.NewLine}{string.Join(Environment.NewLine, missing)}");
    }

    // A default of string.Empty means "optional override", not an address the scraper fetches.
    [GeneratedRegex("""GetString\("(?<key>\w*Url|endpoint)",(?>\s*)(?!string\.Empty)""")]
    private static partial Regex AddressSetting();

    [GeneratedRegex("""\(N'(?<code>[A-Z0-9]+)',\s*N'(?<key>\w+)',\s*N'(?<value>[^']*)'\)""")]
    private static partial Regex SeedRow();
}
