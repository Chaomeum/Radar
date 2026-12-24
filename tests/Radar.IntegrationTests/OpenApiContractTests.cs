using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Radar.Api.Infrastructure.Security;
using Radar.IntegrationTests.Infrastructure;

namespace Radar.IntegrationTests;

/// <summary>The OpenAPI document the running API serves is the committed contract, and the README documents every route in it.</summary>
[Collection(RadarCollection.Name)]
public sealed class OpenApiContractTests(RadarFixture fixture)
{
    private const string UpdateVariable = "RADAR_UPDATE_CONTRACTS";

    private static readonly string[] DevelopmentHeaders =
    [
        DevelopmentAuthenticationHandler.ApplicationHeader,
        DevelopmentAuthenticationHandler.ApiKeyHeader,
        DevelopmentAuthenticationHandler.RolesHeader,
    ];

    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    [Fact]
    public async Task the_served_openapi_document_is_the_committed_contract()
    {
        var served = await ServedContractAsync();
        var file = Path.Combine(RepositoryRoot(), "contracts", "openapi", "radar-v1.json");

        if (Environment.GetEnvironmentVariable(UpdateVariable) == "1")
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            await File.WriteAllTextAsync(file, served + "\n");
        }

        Assert.True(File.Exists(file), $"Missing contracts/openapi/radar-v1.json; generate it with {UpdateVariable}=1.");
        var committed = (await File.ReadAllTextAsync(file)).ReplaceLineEndings("\n").TrimEnd('\n');
        Assert.True(
            string.Equals(served, committed, StringComparison.Ordinal),
            $"The API contract changed. If it is intended, regenerate it with {UpdateVariable}=1 and commit contracts/openapi/radar-v1.json.");
    }

    [Fact]
    public async Task the_readme_documents_every_route_of_the_contract()
    {
        var document = JsonNode.Parse(await ServedContractAsync())!;
        var readme = (await File.ReadAllTextAsync(Path.Combine(RepositoryRoot(), "README.md"))).ReplaceLineEndings("\n");

        var missing = new List<string>();
        foreach (var (path, item) in document["paths"]!.AsObject())
        {
            var documented = path["/api/v1".Length..];
            var parent = documented[..documented.LastIndexOf('/')];
            var tail = documented[(documented.LastIndexOf('/') + 1)..];
            if (!readme.Contains(documented, StringComparison.Ordinal) && !readme.Contains($"{parent}[/{tail}]", StringComparison.Ordinal))
            {
                missing.Add($"{string.Join('/', item!.AsObject().Select(operation => operation.Key.ToUpperInvariant()))} {documented}");
            }
        }

        Assert.True(missing.Count == 0, $"The README does not document: {string.Join("; ", missing)}.");
    }

    private async Task<string> ServedContractAsync()
    {
        using var client = fixture.Factory.CreateClient();
        var document = await client.GetFromJsonAsync<JsonNode>("/openapi/v1.json") ?? throw new InvalidOperationException("Empty OpenAPI document.");
        var root = document.AsObject();
        root.Remove("servers");

        // The development headers only exist without JWT; the contract is the one of the environments with Entra ID.
        foreach (var operation in root["paths"]!.AsObject().SelectMany(path => path.Value!.AsObject()).Select(entry => entry.Value!.AsObject()))
        {
            if (operation["parameters"] is JsonArray parameters)
            {
                foreach (var header in parameters.Where(p => DevelopmentHeaders.Contains((string?)p?["name"], StringComparer.OrdinalIgnoreCase)).ToList())
                {
                    parameters.Remove(header);
                }
            }
        }

        return document.ToJsonString(Indented).ReplaceLineEndings("\n");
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
