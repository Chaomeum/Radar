using System.Text.Json;
using Radar.Api.Results;

namespace Radar.UnitTests.Results;

/// <summary>Covers the pure normalisation rules <see cref="SearchResultsIngestor"/> applies to what a worker sends.</summary>
public sealed class SearchResultsIngestorNormalisationTests
{
    [Theory]
    [InlineData("https://example.test/a", "https://example.test/a")]
    [InlineData("http://example.test/a", "http://example.test/a")]
    [InlineData("javascript:alert(1)", null)]
    [InlineData("file:///etc/passwd", null)]
    [InlineData("/relative/path", null)]
    [InlineData(null, null)]
    public void only_absolute_web_urls_are_kept(string? sent, string? expected)
    {
        Assert.Equal(expected, SearchResultsIngestor.SafeUrl(sent));
    }

    [Theory]
    [InlineData("""{"a":1}""", """{"a":1}""")]
    [InlineData("""[1,2]""", """[1,2]""")]
    [InlineData("null", "{}")]
    [InlineData("42", """{"value":42}""")]
    [InlineData("\"text\"", """{"value":"text"}""")]
    public void a_payload_is_always_stored_as_a_json_object_or_array(string json, string expected)
    {
        using var document = JsonDocument.Parse(json);

        Assert.Equal(expected, SearchResultsIngestor.PayloadOf(document.RootElement));
    }

    [Fact]
    public void a_missing_payload_is_stored_as_an_empty_object()
    {
        Assert.Equal("{}", SearchResultsIngestor.PayloadOf(default));
    }
}
