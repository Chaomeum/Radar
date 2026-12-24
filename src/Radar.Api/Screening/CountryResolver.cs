using System.Globalization;
using System.Text;

namespace Radar.Api.Screening;

/// <summary>
/// Resolves the country of a subject to its ISO 3166-1 alpha-2 code. It accepts the alpha-2 code (<c>PE</c>), the alpha-3 code
/// (<c>PER</c>) or the name of the country in English, in its own language or in Spanish, without
/// regard to case or accents.
/// </summary>
public static class CountryResolver
{
    private static readonly Lazy<IReadOnlyDictionary<string, string>> Index = new(BuildIndex);
    private static readonly Lazy<IReadOnlyDictionary<string, string>> NamesByCode = new(() => CountryNames.All.ToDictionary(entry => entry.Code, entry => entry.Name, StringComparer.Ordinal));

    // Spanish names that the platform does not provide; the rest come from RegionInfo.
    private static readonly (string Code, string[] Names)[] SpanishNames =
    [
        ("PE", ["Perú"]), ("US", ["Estados Unidos", "Estados Unidos de America", "EEUU", "EE.UU.", "USA"]),
        ("CO", ["Colombia"]), ("MX", ["México"]), ("BR", ["Brasil"]), ("CA", ["Canadá"]), ("ES", ["España"]),
        ("AR", ["Argentina"]), ("CL", ["Chile"]), ("EC", ["Ecuador"]), ("BO", ["Bolivia"]), ("PY", ["Paraguay"]),
        ("UY", ["Uruguay"]), ("VE", ["Venezuela"]), ("PA", ["Panamá"]), ("CR", ["Costa Rica"]), ("GT", ["Guatemala"]),
        ("HN", ["Honduras"]), ("SV", ["El Salvador"]), ("NI", ["Nicaragua"]), ("CU", ["Cuba"]),
        ("DO", ["República Dominicana"]), ("PR", ["Puerto Rico"]), ("DE", ["Alemania"]), ("FR", ["Francia"]),
        ("GB", ["Reino Unido", "UK", "Inglaterra", "Gran Bretaña"]), ("IT", ["Italia"]), ("PT", ["Portugal"]),
        ("NL", ["Países Bajos", "Holanda"]), ("BE", ["Bélgica"]), ("CH", ["Suiza"]), ("SE", ["Suecia"]),
        ("NO", ["Noruega"]), ("DK", ["Dinamarca"]), ("FI", ["Finlandia"]), ("IE", ["Irlanda"]), ("AT", ["Austria"]),
        ("PL", ["Polonia"]), ("GR", ["Grecia"]), ("RU", ["Rusia"]), ("UA", ["Ucrania"]), ("TR", ["Turquía"]),
        ("CN", ["China"]), ("JP", ["Japón"]), ("KR", ["Corea del Sur"]), ("KP", ["Corea del Norte"]),
        ("IN", ["India"]), ("IR", ["Irán"]), ("IQ", ["Irak"]), ("IL", ["Israel"]), ("SA", ["Arabia Saudita", "Arabia Saudí"]),
        ("AE", ["Emiratos Árabes Unidos"]), ("EG", ["Egipto"]), ("ZA", ["Sudáfrica"]), ("AU", ["Australia"]),
        ("NZ", ["Nueva Zelanda"]), ("SY", ["Siria"]), ("AF", ["Afganistán"]), ("LB", ["Líbano"]), ("MA", ["Marruecos"]),
    ];

    /// <summary>Resolves the country.</summary>
    /// <param name="value">Code or name of the country.</param>
    /// <returns>The ISO alpha-2 code in upper case, or <see langword="null"/> if it is not recognized.</returns>
    public static string? Resolve(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        return Index.Value.TryGetValue(Key(value), out var code) ? code : null;
    }

    /// <summary>The ISO 3166-1 alpha-2 codes the platform knows, with their name in Spanish, ordered by name.</summary>
    public static IReadOnlyList<(string Code, string Name)> Countries => CountryNames.All;

    /// <summary>The name of a country in Spanish.</summary>
    /// <param name="code">ISO alpha-2 code.</param>
    /// <returns>The Spanish name, or <see langword="null"/> when the code is not known.</returns>
    public static string? NameOf(string? code) =>
        code is null ? null : NamesByCode.Value.GetValueOrDefault(code.Trim().ToUpperInvariant());
    private static Dictionary<string, string> BuildIndex()
    {
        var index = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var culture in CultureInfo.GetCultures(CultureTypes.SpecificCultures))
        {
            RegionInfo region;
            try
            {
                region = new RegionInfo(culture.Name);
            }
            catch (ArgumentException)
            {
                continue;
            }

            var code = region.TwoLetterISORegionName.ToUpperInvariant();
            if (code.Length != 2)
            {
                continue;
            }

            Add(index, code, code);
            Add(index, region.ThreeLetterISORegionName, code);
            Add(index, region.EnglishName, code);
            Add(index, region.NativeName, code);
        }

        foreach (var (code, names) in SpanishNames)
        {
            Add(index, code, code);
            foreach (var name in names)
            {
                Add(index, name, code);
            }
        }

        foreach (var (code, name) in CountryNames.All)
        {
            Add(index, name, code);
        }

        return index;
    }

    private static void Add(Dictionary<string, string> index, string? name, string code)
    {
        if (!string.IsNullOrWhiteSpace(name))
        {
            index.TryAdd(Key(name), code);
        }
    }

    private static string Key(string value)
    {
        var decomposed = value.Trim().Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);
        foreach (var c in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            builder.Append(char.IsLetterOrDigit(c) ? char.ToLowerInvariant(c) : ' ');
        }

        return string.Join(' ', builder.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }
}
