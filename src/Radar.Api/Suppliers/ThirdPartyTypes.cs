namespace Radar.Api.Suppliers;

/// <summary>The kinds of third party the inventory tells apart, with their Spanish names for the Excel and the portal.</summary>
public static class ThirdPartyTypes
{
    /// <summary>A supplier of goods or services.</summary>
    public const string Supplier = "Supplier";

    /// <summary>A customer.</summary>
    public const string Customer = "Customer";

    /// <summary>A business partner or associate.</summary>
    public const string Partner = "Partner";

    /// <summary>Any other third party.</summary>
    public const string Other = "Other";

    /// <summary>The codes the API accepts.</summary>
    public static readonly IReadOnlyList<string> All = [Supplier, Customer, Partner, Other];

    /// <summary>The Spanish name of a code.</summary>
    public static string Label(string code) => code switch
    {
        Supplier => "Proveedor",
        Customer => "Cliente",
        Partner => "Socio",
        _ => "Otro",
    };

    /// <summary>Reads a code or its Spanish name, in any case and with or without accents.</summary>
    /// <param name="value">What the caller sent.</param>
    /// <returns>The code, or <see langword="null"/> when it is not one of the list.</returns>
    public static string? Parse(string? value) => Catalog.Match(value, All, Label);
}
