using System.Globalization;
using System.Text.RegularExpressions;
using Radar.Api;
using Radar.Contracts;

namespace Radar.UnitTests.Support;

/// <summary>The risk categories of the catalog, read from the seed migration embedded in the API.</summary>
internal static partial class SeedTaxonomy
{
    public static IReadOnlyList<RiskCategoryDescriptor> Categories { get; } = Load();

    private static RiskCategoryDescriptor[] Load()
    {
        var assembly = typeof(RadarErrors).Assembly;
        var resource = assembly.GetManifestResourceNames().Single(name => name.EndsWith("__seed_catalog.sql", StringComparison.Ordinal));
        using var stream = assembly.GetManifestResourceStream(resource)!;
        using var reader = new StreamReader(stream);
        var sql = reader.ReadToEnd();

        return [.. CategoryRow().Matches(sql).Select(row => new RiskCategoryDescriptor
        {
            Number = int.Parse(row.Groups["number"].ValueSpan, CultureInfo.InvariantCulture),
            Code = row.Groups["code"].Value,
            Name = Unquote(row.Groups["name"].Value),
            Definition = Unquote(row.Groups["definition"].Value),
            DefaultSeverity = row.Groups["severity"].Value,
        })];
    }

    private static string Unquote(string value) => value.Replace("''", "'", StringComparison.Ordinal);

    [GeneratedRegex(@"\('[0-9a-f-]{36}', (?<number>\d+), N'(?<code>\w+)', N'(?<name>(?:[^']|'')*)',\s*N'(?<definition>(?:[^']|'')*)',\s*N'(?<severity>Low|Medium|High)'\)")]
    private static partial Regex CategoryRow();
}
