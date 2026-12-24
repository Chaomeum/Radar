using System.Text.RegularExpressions;

namespace Radar.ArchitectureTests.Support;

/// <summary>The migration scripts embedded in the API and the rows of <c>radar.sources</c> they insert.</summary>
internal static partial class MigrationScripts
{
    private const string ExpectedColumns = "id,code,name,description,country,category,execution_profile,";

    /// <summary>The resource names of the scripts, in the order they run.</summary>
    public static IReadOnlyList<string> Names { get; } = Codebase.Api.GetManifestResourceNames()
        .Where(name => name.Contains(".Db.Migration.", StringComparison.Ordinal))
        .Order(StringComparer.Ordinal)
        .ToList();

    public static string Read(string resource)
    {
        using var stream = Codebase.Api.GetManifestResourceStream(resource) ?? throw new InvalidOperationException($"{resource} is not embedded in Radar.Api");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    /// <summary>Every source the scripts insert into the catalog, active or not.</summary>
    public static IReadOnlyList<SeededSource> Sources()
    {
        var sources = new List<SeededSource>();
        foreach (var name in Names)
        {
            var script = Comment().Replace(Read(name), "");
            foreach (Match insert in SourcesInsert().Matches(script))
            {
                var columns = Whitespace().Replace(insert.Groups["columns"].Value, "");
                Assert.True(columns.StartsWith(ExpectedColumns, StringComparison.OrdinalIgnoreCase), $"{name}: the insert into radar.sources must start with the columns {ExpectedColumns} to be read by the tests, it has {columns}");

                var values = insert.Groups["values"].Value;
                var rows = SourceRow().Matches(values)
                    .Select(row => new SeededSource(row.Groups["code"].Value, row.Groups["country"].Value, row.Groups["category"].Value, row.Groups["profile"].Value))
                    .ToList();
                Assert.True(rows.Count == RowStart().Matches(values).Count, $"{name}: a row of radar.sources does not have the shape the tests read");
                sources.AddRange(rows);
            }

            foreach (Match change in SourceProfile().Matches(script))
            {
                var index = sources.FindIndex(source => source.Code == change.Groups["code"].Value);
                Assert.True(index >= 0, $"{name}: the profile of {change.Groups["code"].Value} changes before the source is inserted");
                sources[index] = sources[index] with { ExecutionProfile = change.Groups["profile"].Value };
            }
        }

        return sources;
    }

    /// <summary>The codes of the sources that are active once every script has run: inserted active and not deactivated by a later UPDATE.</summary>
    public static IReadOnlySet<string> ActiveSourceCodes()
    {
        var active = new HashSet<string>(StringComparer.Ordinal);
        foreach (var name in Names)
        {
            var script = Comment().Replace(Read(name), "");
            foreach (Match insert in SourcesInsert().Matches(script))
            {
                active.UnionWith(SourceRow().Matches(insert.Groups["values"].Value).Select(row => row.Groups["code"].Value));
            }

            foreach (Match update in SourceActivation().Matches(script))
            {
                var code = update.Groups["code"].Value;
                if (update.Groups["flag"].Value == "1")
                {
                    active.Add(code);
                }
                else
                {
                    active.Remove(code);
                }
            }
        }

        return active;
    }

    [GeneratedRegex(@"^\s*--.*$", RegexOptions.Multiline)]
    private static partial Regex Comment();

    [GeneratedRegex(@"UPDATE\s+radar\.sources\s+SET\s+is_active\s*=\s*(?<flag>[01])[^;]*?WHERE\s+code\s*=\s*N'(?<code>[A-Z]+)'", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex SourceActivation();

    [GeneratedRegex(@"UPDATE\s+radar\.sources\s+SET[^;]*?execution_profile\s*=\s*N'(?<profile>\w+)'[^;]*?WHERE\s+code\s*=\s*N'(?<code>[A-Z]+)'", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex SourceProfile();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();

    [GeneratedRegex(@"INSERT\s+INTO\s+radar\.sources\s*\((?<columns>[^)]*)\)\s*VALUES(?<values>.*?);[ \t]*\r?$", RegexOptions.Singleline | RegexOptions.Multiline | RegexOptions.IgnoreCase)]
    private static partial Regex SourcesInsert();

    [GeneratedRegex(@"\(\s*'[0-9a-f-]{36}',\s*N'(?<code>[A-Z]+)',\s*N'(?:[^']|'')*',\s*N'(?:[^']|'')*',\s*N'(?<country>[A-Z]+)',\s*N'(?<category>\w+)',\s*N'(?<profile>\w+)'")]
    private static partial Regex SourceRow();

    [GeneratedRegex(@"\(\s*'[0-9a-f-]{36}'")]
    private static partial Regex RowStart();
}
