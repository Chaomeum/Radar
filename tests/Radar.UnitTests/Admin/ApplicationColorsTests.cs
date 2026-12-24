using FvIntegrityAi.Chassis.Errors;
using Radar.Api;
using Radar.Api.Admin;

namespace Radar.UnitTests.Admin;

public sealed class ApplicationColorsTests
{
    [Theory]
    [InlineData("navy", "navy")]
    [InlineData("burgundy", "burgundy")]
    [InlineData("forest", "forest")]
    [InlineData("plum", "plum")]
    [InlineData("teal", "teal")]
    [InlineData("umber", "umber")]
    [InlineData(" Teal ", "teal")]
    public void a_key_of_the_palette_is_accepted(string value, string expected)
    {
        Assert.Equal(expected, ApplicationColors.Normalize(value));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void no_colour_clears_it_so_the_portal_derives_one(string? value)
    {
        Assert.Null(ApplicationColors.Normalize(value));
    }

    [Theory]
    [InlineData("red")]
    [InlineData("#1a2b3c")]
    [InlineData("navy-blue")]
    [InlineData("rgb(0,0,128)")]
    public void a_value_outside_the_palette_is_rejected_with_its_own_code(string value)
    {
        var error = Assert.Throws<DomainException>(() => ApplicationColors.Normalize(value));

        Assert.Equal(RadarErrors.ApplicationColorInvalid, error.Error);
    }
}
