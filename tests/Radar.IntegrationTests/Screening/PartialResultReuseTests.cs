using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Radar.Api.Results;
using Radar.Contracts;
using Radar.IntegrationTests.Infrastructure;

namespace Radar.IntegrationTests.Screening;

/// <summary>
/// ADR 0012, point 1: a partial result (some queries of the source failed) is stored but never reused by the cache, while a
/// complete one is reused within <c>cache_ttl_hours</c>.
/// </summary>
[Collection(RadarCollection.Name)]
public sealed class PartialResultReuseTests(RadarFixture fixture)
{
    [Fact]
    public async Task a_partial_result_is_not_reused_by_a_later_screening_of_the_same_subject()
    {
        var caller = await fixture.SeedTenantAsync("partial-reuse");
        using var client = fixture.Factory.CreateClient();

        var first = await CreateAndCompleteAsync(client, caller, "partial-reuse-1", isPartial: true);
        var second = await CreateAsync(client, caller, "partial-reuse-2");

        Assert.False(await fixture.ScalarAsync<bool>("SELECT from_cache FROM radar.source_searches WHERE id = @id", ("@id", second.SearchId)));
        Assert.NotEqual(first.ResultId, second.ResultId);
        Assert.Equal(1, await fixture.ScalarAsync<int>(
            "SELECT COUNT(*) FROM radar.source_results WHERE id = @id AND is_partial = 1 AND expires_at = retrieved_at",
            ("@id", first.ResultId)));

        using var results = await client.SendAsync(Screenings.Get(caller.Application, caller.Tenant, $"/api/v1/screenings/{first.ScreeningId}/results"));
        var result = (await results.Content.ReadFromJsonAsync<JsonElement>())
            .GetProperty("subjects")[0].GetProperty("sources")[0].GetProperty("result");
        Assert.True(result.GetProperty("isPartial").GetBoolean());
    }

    [Fact]
    public async Task a_complete_result_is_reused_by_a_later_screening_of_the_same_subject()
    {
        var caller = await fixture.SeedTenantAsync("complete-reuse");
        using var client = fixture.Factory.CreateClient();

        var first = await CreateAndCompleteAsync(client, caller, "complete-reuse-1", isPartial: false);
        var second = await CreateAsync(client, caller, "complete-reuse-2");

        Assert.True(await fixture.ScalarAsync<bool>("SELECT from_cache FROM radar.source_searches WHERE id = @id", ("@id", second.SearchId)));
        Assert.Equal(first.ResultId, second.ResultId);
    }

    private async Task<(Guid ScreeningId, Guid SearchId, Guid ResultId)> CreateAndCompleteAsync(
        HttpClient client, (string Application, string Tenant) caller, string reference, bool isPartial)
    {
        var created = await CreateAsync(client, caller, reference);
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var ingestor = scope.ServiceProvider.GetRequiredService<SearchResultsIngestor>();
        Assert.True(await ingestor.CompleteAsync(Completed(created.SearchId, created.ResultId, isPartial), CancellationToken.None));
        return created;
    }

    private async Task<(Guid ScreeningId, Guid SearchId, Guid ResultId)> CreateAsync(HttpClient client, (string Application, string Tenant) caller, string reference)
    {
        using var created = await client.SendAsync(Screenings.Create(caller.Application, caller.Tenant, "Reuse Subject SA", reference));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var screeningId = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        var searchId = await fixture.ScalarAsync<Guid>("SELECT id FROM radar.source_searches WHERE screening_request_id = @id", ("@id", screeningId));
        var resultId = await fixture.ScalarAsync<Guid>("SELECT source_result_id FROM radar.source_searches WHERE id = @id", ("@id", searchId));
        return (screeningId, searchId, resultId);
    }

    private static SearchCompletedMessage Completed(Guid searchId, Guid resultId, bool isPartial) => new()
    {
        MessageId = Guid.NewGuid(),
        SearchId = searchId,
        ResultId = resultId,
        SourceCode = "OFAC",
        HasMatches = false,
        MatchCount = 0,
        PayloadSchemaVersion = 1,
        Payload = JsonDocument.Parse("""{"matches":[]}""").RootElement.Clone(),
        IsPartial = isPartial,
        DurationMs = 10,
        Attempts = 1,
        CompletedAt = DateTimeOffset.UtcNow.AddSeconds(-1),
    };
}
