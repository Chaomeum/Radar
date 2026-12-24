using System.Text.RegularExpressions;
using Radar.ArchitectureTests.Support;

namespace Radar.ArchitectureTests.Architecture;

/// <summary>
/// The scripts of the single database: versioned, in the schema radar, with lower snake_case objects and generic tables. A source never gets its own table: its detail goes in the
/// payload of the generic tables.
/// </summary>
public sealed partial class MigrationScriptsTests
{
    public static TheoryData<string> Scripts()
    {
        var data = new TheoryData<string>();
        foreach (var name in MigrationScripts.Names) data.Add(name);
        return data;
    }

    [Fact]
    public void the_api_embeds_the_scripts() => Assert.NotEmpty(MigrationScripts.Names);

    [Theory]
    [MemberData(nameof(Scripts))]
    public void the_name_of_the_script_is_versioned_lower_snake_case(string resource) =>
        Assert.Matches(@"\.V\d{14}__[a-z][a-z0-9_]*\.sql$", resource);

    [Theory]
    [MemberData(nameof(Scripts))]
    public void the_script_never_uses_dbo(string resource) =>
        Assert.DoesNotMatch(@"(?i)\bdbo\b", MigrationScripts.Read(resource));

    [Theory]
    [MemberData(nameof(Scripts))]
    public void the_script_has_no_entity_framework_leftovers(string resource) =>
        Assert.DoesNotContain("__EFMigrationsHistory", MigrationScripts.Read(resource), StringComparison.OrdinalIgnoreCase);

    [Theory]
    [MemberData(nameof(Scripts))]
    public void the_script_creates_tables_only_in_the_schema_radar(string resource)
    {
        var tables = CreateTable().Matches(MigrationScripts.Read(resource)).Select(match => match.Groups["name"].Value);

        Assert.All(tables, table => Assert.StartsWith("radar.", table, StringComparison.Ordinal));
    }

    [Theory]
    [MemberData(nameof(Scripts))]
    public void the_script_declares_only_lower_snake_case_objects(string resource)
    {
        var names = ObjectName().Matches(MigrationScripts.Read(resource)).Select(match => match.Groups[1].Value).ToList();

        Assert.NotEmpty(names);
        Assert.All(names, name => Assert.Matches("^[a-z][a-z0-9_]*$", name));
    }

    [Theory]
    [MemberData(nameof(Scripts))]
    public void the_script_creates_views_only_in_the_schema_reporting_named_by_version(string resource)
    {
        var views = CreateView().Matches(MigrationScripts.Read(resource)).Select(match => match.Groups["name"].Value);

        Assert.All(views, view => Assert.Matches(@"^reporting\.v\d+_[a-z][a-z0-9_]*$", view));
    }

    [Theory]
    [MemberData(nameof(Scripts))]
    public void every_view_the_script_mentions_is_found_by_the_view_rules(string resource)
    {
        var script = MigrationScripts.Read(resource);

        Assert.Equal(Regex.Count(script, @"(?-i)\bVIEW\s+\w"), CreateView().Matches(script).Count);
    }

    [Fact]
    public void the_reporting_script_creates_its_views_and_names_its_schema_and_role()
    {
        var script = MigrationScripts.Read(MigrationScripts.Names.Single(name => name.EndsWith("__reporting_views_v1.sql", StringComparison.Ordinal)));

        Assert.NotEmpty(CreateView().Matches(script));
        var names = ObjectName().Matches(script).Select(match => match.Groups[1].Value).ToList();
        Assert.Contains("reporting", names);
        Assert.Contains("radar_reporting_reader", names);
    }

    [Fact]
    public void no_table_is_named_after_a_source()
    {
        var codes = MigrationScripts.Sources().Select(source => source.Code.ToLowerInvariant()).ToHashSet(StringComparer.Ordinal);
        var tables = MigrationScripts.Names
            .SelectMany(resource => CreateTable().Matches(MigrationScripts.Read(resource)).Select(match => match.Groups["name"].Value["radar.".Length..]))
            .ToList();

        Assert.NotEmpty(codes);
        Assert.NotEmpty(tables);
        Codebase.AssertNone(
            tables.Where(table => table.Split('_').Any(codes.Contains)),
            "the tables are generic: what is particular to a source goes in the payload of source_results, not in a table of its own");
    }

    [GeneratedRegex(@"CREATE\s+TABLE\s+(?<name>[\w.\[\]]+)", RegexOptions.IgnoreCase)]
    private static partial Regex CreateTable();

    [GeneratedRegex(@"CREATE\s+(?:OR\s+ALTER\s+)?VIEW\s+(?<name>[\w.\[\]]+)", RegexOptions.IgnoreCase)]
    private static partial Regex CreateView();

    // Data scripts name their target too. "ADD CONSTRAINT x" names the constraint, not the keyword.
    [GeneratedRegex(@"(?:CREATE\s+(?:OR\s+ALTER\s+)?(?:UNIQUE\s+)?(?:NONCLUSTERED\s+)?(?:TABLE|INDEX|VIEW|SCHEMA|ROLE)|CONSTRAINT|(?-i:ALTER\s+TABLE|ADD(?:\s+CONSTRAINT)?|INSERT\s+INTO|UPDATE))\s+(?:(?:radar|reporting)\.)?\[?(\w+)\]?", RegexOptions.IgnoreCase)]
    private static partial Regex ObjectName();
}
