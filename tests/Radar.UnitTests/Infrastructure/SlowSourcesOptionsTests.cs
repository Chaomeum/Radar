using Radar.Api.Infrastructure.Messaging;
using Radar.Contracts;

namespace Radar.UnitTests.Infrastructure;

/// <summary>Only the listed sources whose catalog profile is <c>Http</c> move to the <c>Slow</c> profile, and only when enabled.</summary>
public sealed class SlowSourcesOptionsTests
{
    [Fact]
    public void a_listed_source_outside_the_http_profile_keeps_its_profile()
    {
        var options = new SlowSourcesOptions { Enabled = true, Sources = ["SUNAT"] };

        Assert.Equal(ExecutionProfile.Browser, options.ProfileFor("SUNAT", ExecutionProfile.Browser));
    }

    [Theory]
    [InlineData("OFAC", ExecutionProfile.Slow)]
    [InlineData("ofac", ExecutionProfile.Slow)]
    [InlineData("AM", ExecutionProfile.Http)]
    public void a_configured_list_replaces_the_default_sources(string source, ExecutionProfile expected)
    {
        var options = new SlowSourcesOptions { Enabled = true, Sources = ["OFAC"] };

        Assert.Equal(expected, options.ProfileFor(source, ExecutionProfile.Http));
    }
}
