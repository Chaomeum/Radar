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
}
