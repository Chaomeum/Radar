using System.Text.Json;
using System.Text.Json.Serialization;
using Radar.Api.Domain.Screening;
using Radar.Api.Infrastructure.Persistence;
using Radar.Api.Screening;
using Radar.Api.Suppliers;
using Radar.Contracts;

namespace Radar.Api.Monitoring;

/// <summary>
/// Which suppliers of the portfolio a monitoring schedule screens: all of them, or those that match every filled filter (inside a filter any
/// value matches). It is saved as <c>scope_all</c> plus a versioned JSON of the filters, and it is also the shape of the API.
/// </summary>
/// <param name="All">true: every active supplier; the filters are then ignored.</param>
/// <param name="ThirdPartyTypes">Kinds of third party: Supplier, Customer, Partner or Other.</param>
/// <param name="Sectors">Sectors of the catalogue (<c>Technology</c>, <c>Mining</c>...).</param>
/// <param name="Countries">ISO 3166-1 alpha-2 codes.</param>
/// <param name="RiskLevels">Current risk level: None, Low, Medium or High (the one of the latest screening).</param>
/// <param name="PersonTypes">Company or Person.</param>
public sealed record MonitoringScope(
    bool All,
    IReadOnlyList<string>? ThirdPartyTypes = null,
    IReadOnlyList<string>? Sectors = null,
    IReadOnlyList<string>? Countries = null,
    IReadOnlyList<string>? RiskLevels = null,
    IReadOnlyList<string>? PersonTypes = null)
{
    /// <summary>Version of the saved JSON.</summary>
    public const int Version = 1;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };

    /// <summary>Every active supplier.</summary>
    public static MonitoringScope Everything { get; } = new(true);

    /// <summary>Whether it has at least one filter value.</summary>
    [JsonIgnore]
    public bool HasFilters => Filled(ThirdPartyTypes) || Filled(Sectors) || Filled(Countries) || Filled(RiskLevels) || Filled(PersonTypes);

    /// <summary>Reads the scope of a saved schedule; an unreadable filter falls back to every supplier.</summary>
    /// <param name="plan">The schedule.</param>
    /// <returns>The scope.</returns>
    public static MonitoringScope Of(MonitoringPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        if (plan.ScopeAll || string.IsNullOrWhiteSpace(plan.ScopeFilter))
        {
            return Everything;
        }

        try
        {
            var saved = JsonSerializer.Deserialize<SavedScope>(plan.ScopeFilter, Json);
            return saved is null ? Everything : new MonitoringScope(false, saved.ThirdPartyTypes, saved.Sectors, saved.Countries, saved.RiskLevels, saved.PersonTypes);
        }
        catch (JsonException)
        {
            return Everything;
        }
    }

    /// <summary>The JSON to save in <c>scope_filter</c>; null for every supplier.</summary>
    /// <returns>The JSON or null.</returns>
    public string? ToJson() => All ? null : JsonSerializer.Serialize(new SavedScope(Version, ThirdPartyTypes, Sectors, Countries, RiskLevels, PersonTypes), Json);

    /// <summary>Keeps the active suppliers this scope selects.</summary>
    /// <param name="suppliers">The suppliers of the tenant.</param>
    /// <returns>The selected ones.</returns>
    public IQueryable<Supplier> Apply(IQueryable<Supplier> suppliers)
    {
        ArgumentNullException.ThrowIfNull(suppliers);
        if (All || !HasFilters)
        {
            return suppliers;
        }

        if (Filled(ThirdPartyTypes))
        {
            var types = ThirdPartyTypes!.ToList();
            suppliers = suppliers.Where(supplier => supplier.ThirdPartyType != null && types.Contains(supplier.ThirdPartyType));
        }

        if (Filled(Sectors))
        {
            var sectors = Sectors!.ToList();
            suppliers = suppliers.Where(supplier => supplier.Sector != null && sectors.Contains(supplier.Sector));
        }

        if (Filled(Countries))
        {
            var countries = Countries!.ToList();
            suppliers = suppliers.Where(supplier => countries.Contains(supplier.Country));
        }

        if (Filled(RiskLevels))
        {
            var risks = RiskLevels!.Select(risk => Enum.Parse<RiskLevel>(risk, ignoreCase: true)).ToList();
            suppliers = suppliers.Where(supplier => supplier.LastRiskLevel != null && risks.Contains(supplier.LastRiskLevel.Value));
        }

        if (Filled(PersonTypes))
        {
            var kinds = PersonTypes!.Select(kind => Enum.Parse<SubjectType>(kind, ignoreCase: true)).ToList();
            suppliers = suppliers.Where(supplier => kinds.Contains(supplier.SupplierType));
        }

        return suppliers;
    }

    /// <summary>The scope in words, in Spanish, for the portal, the email and the run.</summary>
    /// <returns>For example <c>Third party type: Supplier</c>, in Spanish.</returns>
    public string Describe()
    {
        if (All || !HasFilters)
        {
            return "Todos los proveedores";
        }

        var parts = new List<string>();
        Add(parts, "Tipo de tercero", ThirdPartyTypes, Suppliers.ThirdPartyTypes.Label);
        Add(parts, "Sector", Sectors, ThirdPartySectors.Label);
        Add(parts, "País", Countries, code => CountryResolver.NameOf(code) ?? code);
        Add(parts, "Nivel de riesgo", RiskLevels, RiskLabel);
        Add(parts, "Tipo de persona", PersonTypes, kind => string.Equals(kind, nameof(SubjectType.Person), StringComparison.OrdinalIgnoreCase) ? "Persona natural" : "Empresa");
        return string.Join(" · ", parts);
    }

    private static string RiskLabel(string risk) => Enum.Parse<RiskLevel>(risk, ignoreCase: true) switch
    {
        RiskLevel.None => "Sin riesgo",
        RiskLevel.Low => "Bajo",
        RiskLevel.Medium => "Medio",
        _ => "Alto",
    };

    private static void Add(List<string> parts, string label, IReadOnlyList<string>? values, Func<string, string> name)
    {
        if (Filled(values))
        {
            parts.Add($"{label}: {string.Join(", ", values!.Select(name))}");
        }
    }

    private static bool Filled(IReadOnlyList<string>? values) => values is { Count: > 0 };

    private sealed record SavedScope(int V, IReadOnlyList<string>? ThirdPartyTypes, IReadOnlyList<string>? Sectors, IReadOnlyList<string>? Countries, IReadOnlyList<string>? RiskLevels, IReadOnlyList<string>? PersonTypes);
}
