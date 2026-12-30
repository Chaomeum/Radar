using Radar.Api.Infrastructure.Persistence;
using Radar.Contracts;

namespace Radar.Api.Screening;

/// <summary>Geographic policy for the T17 name-only pilot. Tenant and subject type checks always apply.</summary>
public static class SearchScope
{
    public const string Recommended = "Recommended";
    public const string Exhaustive = "Exhaustive";
    public const string Custom = "Custom";

    public static bool AllowsForeignName(Source source)
    {
        ArgumentNullException.ThrowIfNull(source);
        var audited = source.Country switch
        {
            "US" => source.Code is "DEA" or "FBI" or "FCPA" or "FINRA" or "FTO" or "PCAOB" or "SECENF" or "TEL",
            "CO" => source.Code is "SIC" or "SIMEVRL",
            "PA" => source.Code is "GACETAPA" or "PANAINHAB" or "PANAMULTA",
            "PE" => source.Code is "MINJUSLJ" or "OEFA" or "SMV",
            "BO" => source.Code == "GACETABO",
            "CA" => source.Code == "CA",
            "VE" => source.Code == "VENDATA",
            _ => false,
        };
        return audited && string.Equals(SourceSettings.Parse(source.Settings).GetString(SearchPlanner.SearchFieldSetting, "name"),
            "name", StringComparison.OrdinalIgnoreCase);
    }

    internal static bool ForeignNameOnly(Source source, string? country, string scope) =>
        scope is Exhaustive or Custom && !string.IsNullOrWhiteSpace(country) &&
        !string.Equals(country, source.Country, StringComparison.OrdinalIgnoreCase) && AllowsForeignName(source);
}
