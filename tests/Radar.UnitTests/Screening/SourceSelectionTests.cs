using FvIntegrityAi.Chassis.Errors;
using Radar.Api;
using Radar.Api.Screening;
using Radar.UnitTests.Support;

namespace Radar.UnitTests.Screening;

public sealed class SourceSelectionTests
{
    [Fact]
    public void returns_the_active_sources_of_the_tenant_ordered_by_code_when_none_is_requested()
    {
        var selection = new[] { CatalogSources.Sunat(), CatalogSources.Ofac(), CatalogSources.Pj(), CatalogSources.Am(), CatalogSources.Onu() };

        var sources = SourceSelection.Resolve(selection, []);

        Assert.Equal(["AM", "OFAC", "ONU", "SUNAT"], sources.Select(source => source.Code));
    }

    [Fact]
    public void narrows_to_the_requested_codes_ignoring_case()
    {
        var sources = SourceSelection.Resolve(CatalogSources.DemoA(), ["sunat", "Ofac"]);

        Assert.Equal(["OFAC", "SUNAT"], sources.Select(source => source.Code));
    }

    [Fact]
    public void rejects_a_source_the_tenant_did_not_choose()
    {
        var exception = Assert.Throws<DomainException>(() => SourceSelection.Resolve(CatalogSources.DemoB(), ["OFAC", "SUNAT"]));

        Assert.Equal(RadarErrors.SourceNotEnabled, exception.Error);
        Assert.Contains("SUNAT", exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("OFAC", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void rejects_an_inactive_source_even_when_the_tenant_chose_it()
    {
        var exception = Assert.Throws<DomainException>(() => SourceSelection.Resolve([CatalogSources.Ofac(), CatalogSources.Pj()], ["PJ"]));

        Assert.Equal(RadarErrors.SourceNotEnabled, exception.Error);
    }

    [Fact]
    public void fails_when_the_tenant_has_no_active_source()
    {
        Assert.Equal(RadarErrors.NoSourcesSelected, Assert.Throws<DomainException>(() => SourceSelection.Resolve([], [])).Error);
        Assert.Equal(RadarErrors.NoSourcesSelected, Assert.Throws<DomainException>(() => SourceSelection.Resolve([CatalogSources.Pj()], [])).Error);
    }
}
