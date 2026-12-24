using Radar.Contracts;

namespace Radar.UnitTests;

/// <summary>Tests of the N and N-1 version window and the <c>event-type</c> check of the Kafka consumers.</summary>
public sealed class MessageCompatibilityTests
{
    [Theory]
    [InlineData(1, 1, true)]
    [InlineData(1, 2, true)]
    [InlineData(2, 2, true)]
    [InlineData(3, 2, false)]
    [InlineData(1, 3, false)]
    [InlineData(0, 1, false)]
    public void Accepts_reads_only_the_current_and_the_previous_version(int version, int current, bool expected) =>
        Assert.Equal(expected, MessageCompatibility.Accepts(version, current));

    [Fact]
    public void Check_accepts_a_matching_event_type_and_version() =>
        Assert.Null(MessageCompatibility.Check(EventTypes.SearchCompleted, EventTypes.SearchCompleted, 1, 1));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("radar.search.failed.v1")]
    [InlineData("radar.search.completed")]
    public void Check_rejects_a_missing_or_wrong_event_type(string? eventType) =>
        Assert.Equal(MessageCompatibility.WrongEventType, MessageCompatibility.Check(eventType, EventTypes.SearchCompleted, 1, 1)?.Reason);

    [Fact]
    public void Check_rejects_a_future_version() =>
        Assert.Equal(MessageCompatibility.UnsupportedVersion, MessageCompatibility.Check("radar.search.completed.v2", EventTypes.SearchCompleted, 2, 1)?.Reason);

    [Fact]
    public void Check_rejects_a_header_that_disagrees_with_the_body() =>
        Assert.Equal(MessageCompatibility.WrongEventType, MessageCompatibility.Check("radar.search.completed.v1", "radar.search.completed.v2", 2, 2)?.Reason);

    [Fact]
    public void Consumers_dead_letter_a_message_with_an_unsupported_version()
    {
        var json = """{"schemaVersion":9,"messageId":"00000000-0000-0000-0000-000000000001"}""";
        Assert.ThrowsAny<Exception>(() => Radar.Api.Infrastructure.Messaging.SearchResultsConsumer.ReadFailed(json, "radar.search.failed.v9"));
    }
}
