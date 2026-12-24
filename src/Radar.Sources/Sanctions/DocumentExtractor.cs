using System.Text.RegularExpressions;

namespace Radar.Sources.Sanctions;

/// <summary>Finds document numbers (tax IDs, passports, national IDs) in free text such as the OFAC remarks.</summary>
public static partial class DocumentExtractor
{
    public static IReadOnlyList<string> Extract(params string?[] texts)
    {
        var documents = new List<string>();
        foreach (var text in texts)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                continue;
            }

            foreach (Match match in Candidate().Matches(text.ToUpperInvariant()))
            {
                if (!match.Value.Any(char.IsAsciiDigit))
                {
                    continue;
                }

                var document = SanctionsScreener.NormalizeDocument(match.Value);
                if (document is not null && !documents.Contains(document))
                {
                    documents.Add(document);
                }
            }
        }

        return documents;
    }

    [GeneratedRegex(@"[A-Z0-9][A-Z0-9\-\.]{4,}[A-Z0-9]", RegexOptions.CultureInvariant)]
    private static partial Regex Candidate();
}
