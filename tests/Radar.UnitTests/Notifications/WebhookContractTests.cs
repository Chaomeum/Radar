using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Schema;
using Radar.Api.Domain.Screening;
using Radar.Api.Infrastructure.Persistence;
using Radar.Api.Notifications;
using Radar.Api.Screening;
using Radar.Contracts;

namespace Radar.UnitTests.Notifications;

/// <summary>The webhook body: its version, absolute links, event types and the committed JSON Schema.</summary>
public sealed class WebhookContractTests
{
    private static readonly Guid ScreeningId = Guid.Parse("11111111-1111-1111-1111-111111111111");

    [Fact]
    public void the_committed_schema_matches_the_body()
    {
        var schema = (JsonObject)JsonSchemaExporter.GetJsonSchemaAsNode(WebhookEvents.Options, typeof(WebhookEvent));
        schema["$schema"] = "https://json-schema.org/draft/2020-12/schema";
        schema["title"] = "WebhookEvent";
        var generated = schema.ToJsonString(new JsonSerializerOptions { WriteIndented = true, NewLine = "\n" });
        var path = Path.Combine(RepositoryRoot(), "contracts", "webhooks", "screening-event.v1.schema.json");
        if (Environment.GetEnvironmentVariable("RADAR_UPDATE_CONTRACTS") == "1")
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, generated + "\n");
        }

        Assert.True(File.Exists(path), $"Missing {path}. Run the tests with RADAR_UPDATE_CONTRACTS=1.");
        Assert.Equal(generated, File.ReadAllText(path).Replace("\r\n", "\n").TrimEnd('\n'));
    }

    [Fact]
    public void the_body_carries_its_version_and_only_the_properties_of_the_schema()
    {
        var json = JsonNode.Parse(WebhookEvents.Serialize(Sample(WebhookEvents.ScreeningCompleted, "https://radar.example.com")))!.AsObject();
        var schema = JsonNode.Parse(File.ReadAllText(Path.Combine(RepositoryRoot(), "contracts", "webhooks", "screening-event.v1.schema.json")))!;

        Assert.Equal(WebhookEvents.CurrentVersion, (int)json["version"]!);
        Assert.Equal(
            [.. schema["properties"]!.AsObject().Select(property => property.Key).Order()],
            [.. json.Select(property => property.Key).Order()]);
        Assert.Equal(
            [.. schema["properties"]!["data"]!["properties"]!.AsObject().Select(property => property.Key).Order()],
            [.. json["data"]!.AsObject().Select(property => property.Key).Order()]);
    }

    [Theory]
    [InlineData("https://radar.example.com")]
    [InlineData("https://radar.example.com/")]
    public void the_links_are_absolute_when_the_public_base_url_is_set(string baseUrl)
    {
        var links = ScreeningPaths.Links(ScreeningId, baseUrl);

        Assert.Equal($"https://radar.example.com/api/v1/screenings/{ScreeningId}", links.Self);
        Assert.Equal($"https://radar.example.com/api/v1/screenings/{ScreeningId}/results", links.Results);
        Assert.True(Uri.IsWellFormedUriString(links.Self, UriKind.Absolute));
    }

    [Fact]
    public void the_links_stay_relative_without_a_public_base_url() =>
        Assert.Equal($"/api/v1/screenings/{ScreeningId}", ScreeningPaths.Links(ScreeningId, null).Self);

    [Theory]
    [InlineData(new string?[] { }, WebhookEvents.ScreeningCompleted)]
    [InlineData(new string?[] { SearchErrorCodes.Timeout }, WebhookEvents.ScreeningCompleted)]
    [InlineData(new string?[] { SearchErrorCodes.Expired }, WebhookEvents.ScreeningExpired)]
    [InlineData(new string?[] { SearchErrorCodes.Cancelled }, WebhookEvents.ScreeningCancelled)]
    [InlineData(new string?[] { SearchErrorCodes.Expired, SearchErrorCodes.Cancelled }, WebhookEvents.ScreeningCancelled)]
    public void cancelled_and_expired_screenings_have_their_own_event_type(string?[] errorCodes, string expected) =>
        Assert.Equal(expected, WebhookEvents.TypeFor(errorCodes));

    private static WebhookEvent Sample(string type, string? baseUrl) => new(
        WebhookEvents.CurrentVersion,
        Guid.Parse("22222222-2222-2222-2222-222222222222"),
        type,
        DateTimeOffset.Parse("2026-12-01T15:04:05+00:00", System.Globalization.CultureInfo.InvariantCulture),
        "demo-a",
        new ScreeningCompletedData(ScreeningId, "caso-123", ScreeningStatus.Completed, new ScreeningSummary(4, 4, 0, 0, 0, 0, 1, RiskLevel.Low), ScreeningPaths.Links(ScreeningId, baseUrl)));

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
