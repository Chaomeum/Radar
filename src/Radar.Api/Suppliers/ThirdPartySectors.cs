namespace Radar.Api.Suppliers;

/// <summary>The catalogue of sectors of the inventory, with their Spanish names for the Excel and the portal.</summary>
public static class ThirdPartySectors
{
    /// <summary>The codes the API accepts.</summary>
    public static readonly IReadOnlyList<string> All =
    [
        "Agriculture", "Mining", "Energy", "Construction", "Manufacturing", "Commerce", "Financial", "Technology", "Telecommunications",
        "Health", "Education", "Transport", "RealEstate", "Services", "Government", "Other",
    ];

    /// <summary>The Spanish name of a code.</summary>
    public static string Label(string code) => code switch
    {
        "Agriculture" => "Agricultura y pesca",
        "Mining" => "Minería e hidrocarburos",
        "Energy" => "Energía y agua",
        "Construction" => "Construcción",
        "Manufacturing" => "Manufactura",
        "Commerce" => "Comercio",
        "Financial" => "Financiero y seguros",
        "Technology" => "Tecnología",
        "Telecommunications" => "Telecomunicaciones",
        "Health" => "Salud",
        "Education" => "Educación",
        "Transport" => "Transporte y logística",
        "RealEstate" => "Inmobiliario",
        "Services" => "Servicios profesionales",
        "Government" => "Sector público",
        _ => "Otro",
    };

    /// <summary>Reads a code or its Spanish name, in any case and with or without accents.</summary>
    /// <param name="value">What the caller sent.</param>
    /// <returns>The code, or <see langword="null"/> when it is not one of the list.</returns>
    public static string? Parse(string? value) => Catalog.Match(value, All, Label);
}
