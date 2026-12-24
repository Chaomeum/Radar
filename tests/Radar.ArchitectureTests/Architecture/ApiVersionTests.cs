using Radar.ArchitectureTests.Support;

namespace Radar.ArchitectureTests.Architecture;

/// <summary>The API version is written once (<c>ApiRoutes</c>): no link, message or log hard-codes <c>/api/v1</c>.</summary>
public sealed class ApiVersionTests
{
    [Fact]
    public void no_code_outside_the_route_prefix_hard_codes_the_api_version()
    {
        var root = SourceFiles.RepositoryRoot();
        var offenders = SourceFiles.InSource(root)
            .Where(file => Path.GetFileName(file) != "ApiRoutes.cs" && file.Contains("Radar.Api", StringComparison.Ordinal))
            .SelectMany(file => File.ReadLines(file)
                .Select((line, index) => (line, index))
                .Where(entry => !entry.line.TrimStart().StartsWith("//", StringComparison.Ordinal) && entry.line.Contains("/api/v1", StringComparison.Ordinal))
                .Select(entry => $"{SourceFiles.Relative(root, file)}:{entry.index + 1}"))
            .ToList();

        Assert.Empty(offenders);
    }
}
