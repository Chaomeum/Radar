using Radar.Api.Domain.Screening;
using Radar.Api.Infrastructure.Persistence;
using Radar.Api.Monitoring;
using Radar.Contracts;

namespace Radar.UnitTests.Monitoring;

public sealed class MonitoringScopeTests
{
    [Fact]
    public void a_scope_without_filters_is_the_whole_portfolio()
    {
        Assert.Equal("Todos los proveedores", new MonitoringScope(true).Describe());
        Assert.Equal("Todos los proveedores", new MonitoringScope(false).Describe());
        Assert.False(new MonitoringScope(false).HasFilters);
    }

    [Fact]
    public void the_filters_survive_the_saved_json()
    {
        var scope = new MonitoringScope(false, Countries: ["PE", "CO"], RiskLevels: ["High"]);
        var plan = new MonitoringPlan { Name = "Critical", TimeOfDay = "09:00", TimeZone = "UTC", ScopeAll = false, ScopeFilter = scope.ToJson() };

        var restored = MonitoringScope.Of(plan);

        Assert.True(restored.HasFilters);
        Assert.Equal(["PE", "CO"], restored.Countries);
        Assert.Equal(["High"], restored.RiskLevels);
        Assert.Contains("Nivel de riesgo: Alto", restored.Describe(), StringComparison.Ordinal);
    }

    [Fact]
    public void the_filters_are_and_between_groups_and_or_inside_a_group()
    {
        Supplier Make(string name, string country, string? type, string? sector, RiskLevel? risk, SubjectType kind = SubjectType.Company) => new()
        {
            Name = name,
            NormalizedName = name,
            Country = country,
            SupplierKey = name,
            ThirdPartyType = type,
            Sector = sector,
            LastRiskLevel = risk,
            SupplierType = kind,
        };

        var suppliers = new[]
        {
            Make("a", "PE", "Supplier", "Mining", RiskLevel.High),
            Make("b", "CO", "Supplier", "Energy", RiskLevel.High),
            Make("c", "PE", "Customer", "Mining", RiskLevel.Low),
            Make("d", "PE", null, null, null, SubjectType.Person),
        }.AsQueryable();

        Names(new MonitoringScope(false, ThirdPartyTypes: ["Supplier", "Customer"]).Apply(suppliers), "a", "b", "c");
        Names(new MonitoringScope(false, ThirdPartyTypes: ["Supplier"], Countries: ["PE", "CO"], Sectors: ["Mining"]).Apply(suppliers), "a");
        Names(new MonitoringScope(false, RiskLevels: ["High", "Low"], Countries: ["PE"]).Apply(suppliers), "a", "c");
        Names(new MonitoringScope(false, PersonTypes: ["Person"]).Apply(suppliers), "d");
        Names(new MonitoringScope(false, ThirdPartyTypes: []).Apply(suppliers), "a", "b", "c", "d");
        Names(MonitoringScope.Everything.Apply(suppliers), "a", "b", "c", "d");
    }

    private static void Names(IQueryable<Supplier> selected, params string[] expected) =>
        Assert.Equal(expected, selected.Select(supplier => supplier.Name).Order().ToArray());
}
