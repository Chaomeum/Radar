using System.Text.RegularExpressions;
using Radar.Api.Infrastructure.OpenApi;

namespace Radar.UnitTests;

/// <summary>Every business error code of the API is in the README table, so the documentation cannot fall behind the code.</summary>
public sealed class ErrorCatalogTests
{
    [Fact]
    public void the_readme_lists_every_error_code_with_its_status()
    {
        var readme = File.ReadAllText(Path.Combine(RepositoryRoot(), "README.md"));
        var rows = Regex.Matches(readme, @"^\| (\d{3}) \| (.+?) \|", RegexOptions.Multiline)
            .SelectMany(row => Regex.Matches(row.Groups[2].Value, "`([A-Z_]+)`").Select(code => (Code: code.Groups[1].Value, Status: int.Parse(row.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture))))
            .ToHashSet();

        var missing = ErrorCatalog.All().Where(error => !rows.Contains((error.Code, error.Status))).Select(error => $"{error.Status} {error.Code}").ToList();

        Assert.True(missing.Count == 0, $"The README table of errors lacks: {string.Join(", ", missing)}.");
    }

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Radar.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("Radar.slnx not found.");
    }
}
