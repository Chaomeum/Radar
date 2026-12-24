using Radar.Sources.Classification;

namespace Radar.UnitTests.Classification;

/// <summary>The Foundry classifier needs an explicit switch; an endpoint alone keeps the taxonomy classifier.</summary>
public sealed class FoundryClassifierOptionsTests
{
    [Theory]
    [InlineData(false, "https://account.cognitiveservices.azure.com/", false)]
    [InlineData(true, null, false)]
    [InlineData(true, "https://account.cognitiveservices.azure.com/", true)]
    public void foundry_is_enabled_only_with_the_switch_and_an_endpoint(bool enabled, string? endpoint, bool expected)
    {
        var options = new FoundryClassifierOptions { Enabled = enabled, Endpoint = endpoint };

        Assert.Equal(expected, options.IsEnabled);
    }
}
