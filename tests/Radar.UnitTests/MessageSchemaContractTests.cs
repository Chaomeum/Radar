using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Schema;
using Radar.Contracts;

namespace Radar.UnitTests;

/// <summary>Compares the JSON Schemas of the Kafka messages in <c>contracts/messages</c> with the ones generated from the C# records.</summary>
public sealed class MessageSchemaContractTests
{
    public static TheoryData<string, Type> Messages => new()
    {
        { "search-requested.v1.schema.json", typeof(SearchRequestedMessage) },
        { "search-completed.v1.schema.json", typeof(SearchCompletedMessage) },
        { "search-failed.v1.schema.json", typeof(SearchFailedMessage) },
    };

    [Theory]
    [MemberData(nameof(Messages))]
    public void Committed_schema_matches_the_records(string file, Type type)
    {
        var generated = Generate(type);
        var path = Path.Combine(RepositoryRoot(), "contracts", "messages", file);
        if (Environment.GetEnvironmentVariable("RADAR_UPDATE_CONTRACTS") == "1")
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, generated + "\n");
        }

        Assert.True(File.Exists(path), $"Missing {path}. Run the tests with RADAR_UPDATE_CONTRACTS=1.");
        Assert.Equal(generated, File.ReadAllText(path).Replace("\r\n", "\n").TrimEnd('\n'));
    }

    private static string Generate(Type type)
    {
        var schema = (JsonObject)JsonSchemaExporter.GetJsonSchemaAsNode(ContractJson.Options, type);
        schema["$schema"] = "https://json-schema.org/draft/2020-12/schema";
        schema["title"] = type.Name;
        return schema.ToJsonString(new JsonSerializerOptions { WriteIndented = true, NewLine = "\n" });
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
