using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Radar.Api.Results;
using Radar.Contracts;
using Radar.IntegrationTests.Infrastructure;

namespace Radar.IntegrationTests;

/// <summary>
/// The shortest complete path: create a screening over HTTP, let the outbox hold the search, deliver the worker's answer to
/// the ingestor (what the Kafka consumer does) and read the completed screening and its results back.
/// </summary>
[Collection(RadarCollection.Name)]
public sealed class ScreeningFlowTests(RadarFixture fixture)
{
    [Fact]
    public async Task a_screening_is_created_completed_by_the_worker_result_and_read_back_with_its_findings()
    {
        var caller = await fixture.SeedTenantAsync("flow");
        using var client = fixture.Factory.CreateClient();

        using var created = await client.SendAsync(Screenings.Create(caller.Application, caller.Tenant, "Flow Subject SA", "flow-1"));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var screening = await created.Content.ReadFromJsonAsync<JsonElement>();
        var screeningId = screening.GetProperty("id").GetGuid();
        Assert.Equal("Pending", screening.GetProperty("status").GetString());

        var searchId = await fixture.ScalarAsync<Guid>(
            "SELECT id FROM radar.source_searches WHERE screening_request_id = @id",
            ("@id", screeningId));
        var resultId = await fixture.ScalarAsync<Guid>(
            "SELECT source_result_id FROM radar.source_searches WHERE id = @id",
            ("@id", searchId));
        var outbox = await fixture.ScalarAsync<int>("SELECT COUNT(*) FROM radar.outbox_messages");
        Assert.True(outbox > 0);

        await using (var scope = fixture.Factory.Services.CreateAsyncScope())
        {
            var ingestor = scope.ServiceProvider.GetRequiredService<SearchResultsIngestor>();
            var stored = await ingestor.CompleteAsync(Completed(searchId, resultId), CancellationToken.None);
            Assert.True(stored);
        }

        using var read = await client.SendAsync(Screenings.Get(caller.Application, caller.Tenant, $"/api/v1/screenings/{screeningId}"));
        var completed = await read.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Completed", completed.GetProperty("status").GetString());

        using var results = await client.SendAsync(Screenings.Get(caller.Application, caller.Tenant, $"/api/v1/screenings/{screeningId}/results"));
        Assert.Equal(HttpStatusCode.OK, results.StatusCode);
        var body = await results.Content.ReadAsStringAsync();
        Assert.Contains("Flow Subject SA", body, StringComparison.Ordinal);
        Assert.Contains("High", body, StringComparison.Ordinal);
    }

    private static SearchCompletedMessage Completed(Guid searchId, Guid resultId) => new()
    {
        MessageId = Guid.NewGuid(),
        SearchId = searchId,
        ResultId = resultId,
        SourceCode = "OFAC",
        HasMatches = true,
        MatchCount = 1,
        Summary = "1 match",
        PayloadSchemaVersion = 1,
        Payload = JsonDocument.Parse("""{"matches":[]}""").RootElement.Clone(),
        Findings =
        [
            new FindingMessage { FindingType = FindingTypes.Sanction, Severity = Severities.High, Description = "OFAC SDN match", MatchedName = "Flow Subject SA" },
        ],
        DurationMs = 10,
        Attempts = 1,
        CompletedAt = DateTimeOffset.UtcNow.AddSeconds(-1),
    };
}
