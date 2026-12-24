namespace Radar.Api.Suppliers;

/// <summary>The declared document type of a third party (RUC, DNI, ...): a code of letters, digits and underscore; the Excel also accepts the Spanish names of the common ones.</summary>
public static class ThirdPartyDocumentTypes
{
    /// <summary>Longest code.</summary>
    public const int MaxLength = 20;

    /// <summary>Normalizes a code or a Spanish name.</summary>
    /// <param name="value">What the caller sent.</param>
    /// <returns>The code in upper case, or <see langword="null"/> when the text is not a valid code.</returns>
    public static string? Parse(string? value)
    {
        var code = Catalog.Fold(value) switch
        {
            "carnedeextranjeria" or "cedulaextranjeria" or "cedulaextranjera" => "CE",
            "cedulaciudadania" => "CC",
            "pasaporte" or "passport" => "PASAPORTE",
            "otro" or "other" => "OTRO",
            _ => (value ?? string.Empty).Trim().ToUpperInvariant().Replace(' ', '_'),
        };
        return code.Length is > 0 and <= MaxLength && code.All(c => char.IsAsciiLetterOrDigit(c) || c == '_') ? code : null;
    }
}
