using System.Text.Json;
using Radar.Sources;

namespace Radar.UnitTests.Sources;

/// <summary>Covers the JSON text readers that every source shares.</summary>
public sealed class JsonElementExtensionsTests
{
    [Theory]
    [InlineData("""{"a":" x "}""", "x")]
    [InlineData("""{"a":"   "}""", null)]
    [InlineData("""{"a":5}""", null)]
    [InlineData("""{"a":null}""", null)]
    [InlineData("""{"b":"x"}""", null)]
    [InlineData("""["a"]""", null)]
    public void text_or_null_returns_only_a_non_blank_trimmed_string(string json, string? expected)
    {
        using var document = JsonDocument.Parse(json);

        Assert.Equal(expected, document.RootElement.TextOrNull("a"));
    }

    [Theory]
    [InlineData("""{"a":" x "}""", "x")]
    [InlineData("""{"a":5}""", "5")]
    [InlineData("""{"a":true}""", "True")]
    [InlineData("""{"a":null}""", null)]
    [InlineData("""{"a":" "}""", null)]
    [InlineData("""{"b":1}""", null)]
    public void scalar_text_or_null_also_returns_numbers_and_booleans(string json, string? expected)
    {
        using var document = JsonDocument.Parse(json);

        Assert.Equal(expected, document.RootElement.ScalarTextOrNull("a"));
    }
}
