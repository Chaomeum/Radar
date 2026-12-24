using FvIntegrityAi.Chassis.Errors;
using Radar.Api;
using Radar.Api.Admin;
using Radar.Api.Screening;

namespace Radar.UnitTests.Admin;

/// <summary>The <c>If-Match</c> precondition and the version-aware links.</summary>
public sealed class EntityTagsTests
{
    private static readonly byte[] Row = [0, 0, 0, 0, 0, 0, 0x0f, 0xa1];

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("*")]
    public void no_precondition_lets_the_change_through(string? header) => Assert.False(EntityTags.Check(header, Row));

    [Theory]
    [InlineData("\"0000000000000fa1\"")]
    [InlineData("W/\"0000000000000fa1\"")]
    public void the_current_tag_is_accepted_strong_or_weak(string header) => Assert.True(EntityTags.Check(header, Row));

    [Fact]
    public void another_tag_is_a_failed_precondition() =>
        Assert.Equal(RadarErrors.PreconditionFailed, Assert.Throws<DomainException>(() => EntityTags.Check("\"abc\"", Row)).Error);

    [Fact]
    public void links_follow_the_version_of_the_request()
    {
        var id = Guid.Parse("11111111-2222-3333-4444-555555555555");
        Assert.Equal($"/api/v2/screenings/{id}", ScreeningPaths.Screening(id, "2"));
        Assert.Equal($"/api/v1/screenings/{id}", ScreeningPaths.Screening(id));
        Assert.Equal("/api/v3/admin/tenants/demo", AdminPaths.Tenant("demo", "3"));
        Assert.Equal("/api/v1", ApiRoutes.Prefix());
    }
}
