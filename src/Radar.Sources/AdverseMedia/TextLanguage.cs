using Radar.Contracts;

namespace Radar.Sources.AdverseMedia;

/// <summary>
/// Tells Spanish from English by their most common function words. The editions of Bing return articles in other languages
/// (an English edition returns Mexican articles about a Venezuelan), and the taxonomy must look for the terms of the
/// language the article is written in.
/// </summary>
internal static class TextLanguage
{
    public const string Spanish = "es";
    public const string English = "en";

    /// <summary>Words that are frequent in one language and rare in the other ("a", "no", "son", "un" are in both).</summary>
    private static readonly HashSet<string> SpanishWords = new(StringComparer.Ordinal)
    {
        "EL", "LA", "LOS", "LAS", "DE", "DEL", "QUE", "Y", "EN", "POR", "CON", "PARA", "UNA", "SE", "SU", "SUS", "ES",
        "LO", "COMO", "MAS", "FUE", "HA", "PERO", "ESTE", "ESTA", "SOBRE", "TRAS", "ENTRE", "SIDO", "HABER", "SIN",
    };

    private static readonly HashSet<string> EnglishWords = new(StringComparer.Ordinal)
    {
        "THE", "OF", "AND", "TO", "IN", "IS", "FOR", "ON", "WITH", "BY", "WAS", "THAT", "FROM", "AT", "HAS", "ARE",
        "WERE", "THIS", "AN", "IT", "ITS", "BE", "HAVE", "WHO", "WHICH", "AFTER", "OVER", "BEEN", "HIS", "HER", "THEIR",
    };

    private const int MinHits = 3;

    /// <summary>
    /// <see cref="Spanish"/> or <see cref="English"/> when its function words are at least <see cref="MinHits"/> and twice
    /// those of the other language; null when the text is too short or mixed.
    /// </summary>
    public static string? Detect(IEnumerable<string?> texts)
    {
        ArgumentNullException.ThrowIfNull(texts);
        var spanish = 0;
        var english = 0;
        foreach (var token in texts.SelectMany(NameNormalizer.Tokens))
        {
            if (SpanishWords.Contains(token))
            {
                spanish++;
            }
            else if (EnglishWords.Contains(token))
            {
                english++;
            }
        }

        if (spanish >= MinHits && spanish >= 2 * english)
        {
            return Spanish;
        }

        return english >= MinHits && english >= 2 * spanish ? English : null;
    }

    /// <summary>Spanish news phrases directly adjacent to a subject name in normalized, space-padded text.</summary>
    public static (bool Reports, bool Acquitted, bool Negated, bool Adverse) MatchSpanishContext(string text, string name)
    {
        bool Has(string phrase) => text.Contains($" {name} {phrase} ", StringComparison.Ordinal);
        bool Before(string phrase) => text.Contains($" {phrase} {name} ", StringComparison.Ordinal);
        var reports = Has("DENUNCIA") || Has("DENUNCIO") || Has("PRESENTO UNA DENUNCIA") || Has("ES DENUNCIANTE");
        var acquitted = Has("FUE ABSUELTA") || Has("FUE ABSUELTO") || Has("HA SIDO ABSUELTA") || Has("HA SIDO ABSUELTO") ||
            Before("ABSOLVIO A") || Before("ABSUELVE A");
        var negated = Has("NO FUE CONDENADA") || Has("NO FUE CONDENADO") || Has("NO FUE ABSUELTA") ||
            Has("NO FUE ABSUELTO") || Has("NO ES INVESTIGADA") || Has("NO ES INVESTIGADO") ||
            Has("NO FUE ACUSADA") || Has("NO FUE ACUSADO") || Has("NO FUE INVESTIGADA") || Has("NO FUE INVESTIGADO") ||
            Before("NO ABSOLVIO A") || Before("NO ABSUELVE A");
        var adverse = Has("FUE CONDENADA") || Has("FUE CONDENADO") || Has("ES INVESTIGADA") || Has("ES INVESTIGADO") ||
            Has("ES ACUSADA") || Has("ES ACUSADO") || Has("FUE DENUNCIADA") || Has("FUE DENUNCIADO");
        return (reports, acquitted, negated, adverse);
    }

    public static string ExplainReview(string reason) => reason switch
    {
        "Acquittal" => "La nota informa de una absolución. Verifica el expediente antes de relacionarla con otros hallazgos.",
        "Complainant" => "El tercero aparece como denunciante. Verifica su rol antes de atribuirle la conducta.",
        "ConflictingOrNegated" => "La nota contiene una negación o señales de roles distintos. Revisa el contexto.",
        _ => "La mención del tercero y del término de riesgo requiere verificar quién realizó la conducta.",
    };
}
