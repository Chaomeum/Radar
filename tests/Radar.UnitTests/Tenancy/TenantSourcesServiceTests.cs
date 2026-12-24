using FvIntegrityAi.Chassis.Errors;
using Radar.Api.Catalog;
using Radar.Api.Tenancy;

namespace Radar.UnitTests.Tenancy;

public sealed class TenantSourcesServiceTests
{
    [Fact]
    public void trims_the_codes_and_removes_the_repeated_ones_ignoring_case()
    {
        var codes = TenantSourcesService.ReadCodes(new SelectSourcesRequest { Sources = [" OFAC ", "AM", "ofac"] });

        Assert.Equal(["OFAC", "AM"], codes);
    }

    [Fact]
    public void an_empty_list_is_a_valid_selection()
    {
        Assert.Empty(TenantSourcesService.ReadCodes(new SelectSourcesRequest { Sources = [] }));
    }

    [Fact]
    public void the_list_is_required_and_its_codes_cannot_be_blank()
    {
        Assert.Equal(CommonError.InvalidField, Assert.Throws<DomainException>(() => TenantSourcesService.ReadCodes(null)).Error);
        Assert.Equal(CommonError.InvalidField, Assert.Throws<DomainException>(() => TenantSourcesService.ReadCodes(new SelectSourcesRequest())).Error);
        Assert.Equal(CommonError.InvalidField, Assert.Throws<DomainException>(() => TenantSourcesService.ReadCodes(new SelectSourcesRequest { Sources = ["OFAC", " "] })).Error);
    }
}
