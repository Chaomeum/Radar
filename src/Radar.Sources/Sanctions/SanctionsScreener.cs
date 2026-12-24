using Radar.Contracts;
using Radar.Sources.Matching;

namespace Radar.Sources.Sanctions;

/// <summary>Screens a subject against a list by name (fuzzy) and by document (exact).</summary>
public static class SanctionsScreener
{
    /// <summary>Documents shorter than this are ignored, to avoid matching short numbers by chance.</summary>
    public const int MinDocumentLength = 6;

    public static IReadOnlyList<SanctionsMatch> Screen(SanctionsList list, SubjectDescriptor subject, double minScore, int maxMatches)
    {
        ArgumentNullException.ThrowIfNull(list);
        ArgumentNullException.ThrowIfNull(subject);

        var name = NormalizedName.For(subject.Name, subject.Type);
        var document = NormalizeDocument(subject.TaxId);
        var wanted = subject.Type == SubjectType.Person ? SanctionsEntryKind.Individual : SanctionsEntryKind.Entity;
        var matches = new List<SanctionsMatch>();

        foreach (var position in list.Candidates(name, document))
        {
            var indexed = list.Entries[position];
            if (indexed.Entry.Kind != wanted)
            {
                continue;
            }

            IndexedName? bestName = null;
            var bestScore = 0d;
            foreach (var candidate in indexed.Names)
            {
                if (!NameSimilarity.MayMatch(name, candidate.Normalized))
                {
                    continue;
                }

                var score = NameSimilarity.Score(name, candidate.Normalized);
                if (score > bestScore)
                {
                    bestScore = score;
                    bestName = candidate;
                }
            }

            var documentMatch = document is not null && indexed.Documents.Contains(document);
            var nameMatch = bestScore >= minScore;
            if (!documentMatch && !nameMatch)
            {
                continue;
            }

            var kind = documentMatch && nameMatch ? SanctionsMatchKind.NameAndDocument : documentMatch ? SanctionsMatchKind.Document : SanctionsMatchKind.Name;
            matches.Add(new SanctionsMatch(
                indexed.Entry,
                bestName?.Original ?? indexed.Entry.PrimaryName,
                bestScore,
                documentMatch ? document : null,
                documentMatch ? 100 : bestScore,
                kind));
        }

        return [.. matches.OrderByDescending(m => m.Score).ThenByDescending(m => m.NameScore).Take(Math.Max(1, maxMatches))];
    }

    /// <summary>Letters and digits only, uppercase; null when too short to compare.</summary>
    public static string? NormalizeDocument(string? document)
    {
        if (string.IsNullOrWhiteSpace(document))
        {
            return null;
        }

        var normalized = new string([.. document.Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant)]);
        return normalized.Length >= MinDocumentLength ? normalized : null;
    }
}
