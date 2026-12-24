using System.Text.Json;
using Radar.Contracts;

namespace Radar.UnitTests.Contracts;

/// <summary>
/// The optional <c>previous</c> of <see cref="SearchRequestedMessage"/> (ADR 0012, point 4): a message without it, from an
/// API that does not attach it, still reads; one with it carries the previous result and the reuse mode.
/// </summary>
public sealed class SearchRequestedMessageTests
{
    private const string WithoutPrevious = """
        {
          "schemaVersion": 1,
          "messageId": "0193a5b0-0000-7000-8000-000000000001",
          "searchId": "0193a5b0-0000-7000-8000-000000000002",
          "resultId": "0193a5b0-0000-7000-8000-000000000003",
          "screeningRequestId": "0193a5b0-0000-7000-8000-000000000004",
          "tenantCode": "acme",
          "requestedAt": "2026-12-10T10:00:00+00:00",
          "source": { "code": "AM", "timeoutSeconds": 120, "maxConcurrency": 2, "payloadSchemaVersion": 1, "settings": {} },
          "subject": { "id": "0193a5b0-0000-7000-8000-000000000005", "type": "Company", "name": "Acme SAC", "country": "PE" }
        }
        """;

    [Fact]
    public void a_message_without_previous_still_deserialises()
    {
        var message = ContractJson.Deserialize<SearchRequestedMessage>(WithoutPrevious);

        Assert.Equal("AM", message.Source.Code);
        Assert.Null(message.Previous);
    }

    [Fact]
    public void the_previous_result_round_trips_with_its_mode_as_text()
    {
        var retrievedAt = new DateTimeOffset(2026, 12, 1, 8, 30, 0, TimeSpan.Zero);
        var message = ContractJson.Deserialize<SearchRequestedMessage>(WithoutPrevious) with
        {
            Previous = new PreviousResultDescriptor
            {
                RetrievedAt = retrievedAt,
                PayloadSchemaVersion = 1,
                Payload = JsonDocument.Parse("""{"articles":[{"url":"https://example.com/a"}]}""").RootElement.Clone(),
                Mode = ReuseMode.Shadow,
            },
        };

        var json = ContractJson.Serialize(message);
        var read = ContractJson.Deserialize<SearchRequestedMessage>(json);

        using var document = JsonDocument.Parse(json);
        Assert.Equal("Shadow", document.RootElement.GetProperty("previous").GetProperty("mode").GetString());
        Assert.NotNull(read.Previous);
        Assert.Equal(retrievedAt, read.Previous.RetrievedAt);
        Assert.Equal(1, read.Previous.PayloadSchemaVersion);
        Assert.Equal(ReuseMode.Shadow, read.Previous.Mode);
        Assert.Equal("https://example.com/a", read.Previous.Payload.GetProperty("articles")[0].GetProperty("url").GetString());
    }
}
