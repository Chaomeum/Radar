using Radar.Contracts;

namespace Radar.UnitTests.Contracts;

/// <summary>Covers the single severity normalisation shared by the ingestion and the risk classifier.</summary>
public sealed class SeveritiesTests
{
    [Theory]
    [InlineData("high", "High")]
    [InlineData(" MEDIUM ", "Medium")]
    [InlineData("Low", "Low")]
    [InlineData("critical", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void severities_are_normalised_or_dropped(string? sent, string? expected)
    {
        Assert.Equal(expected, Severities.Normalize(sent));
    }
}
