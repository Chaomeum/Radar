namespace Radar.Sources.Matching;

/// <summary>
/// Name similarity from 0 to 100, in the style of RapidFuzz: the best of the token sort ratio and a token set ratio
/// that is reduced when the shared words are only a small part of the longer name.
/// </summary>
public static class NameSimilarity
{
    /// <summary>Indel similarity: 200 · LCS / (|a| + |b|).</summary>
    public static double Ratio(ReadOnlySpan<char> a, ReadOnlySpan<char> b)
    {
        if (a.Length == 0 && b.Length == 0)
        {
            return 100;
        }

        if (a.Length == 0 || b.Length == 0)
        {
            return 0;
        }

        return 200.0 * LongestCommonSubsequence(a, b) / (a.Length + b.Length);
    }

    public static double TokenSortRatio(NormalizedName a, NormalizedName b)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        return Ratio(a.SortedValue, b.SortedValue);
    }

    /// <summary>Token set ratio; <paramref name="sharedKeyTokens"/> counts the shared words that are not connectors.</summary>
    public static double TokenSetRatio(NormalizedName a, NormalizedName b, out int sharedKeyTokens)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);

        var shared = new List<string>();
        var onlyA = new List<string>();
        foreach (var token in a.DistinctTokens)
        {
            (Contains(b.DistinctTokens, token) ? shared : onlyA).Add(token);
        }

        var onlyB = b.DistinctTokens.Where(token => !Contains(a.DistinctTokens, token)).ToList();
        sharedKeyTokens = shared.Count(token => !a.IsStopWord(token));

        if (shared.Count > 0 && (onlyA.Count == 0 || onlyB.Count == 0))
        {
            return 100;
        }

        var sect = string.Join(' ', shared);
        var combinedA = Combine(sect, onlyA);
        var combinedB = Combine(sect, onlyB);

        var best = Ratio(combinedA, combinedB);
        if (sect.Length > 0)
        {
            best = Math.Max(best, Math.Max(Ratio(sect, combinedA), Ratio(sect, combinedB)));
        }

        return best;
    }

    /// <summary>The score used to decide a match (0 to 100).</summary>
    public static double Score(NormalizedName a, NormalizedName b)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);

        if (a.Value.Length == 0 || b.Value.Length == 0)
        {
            return 0;
        }

        if (string.Equals(a.Value, b.Value, StringComparison.Ordinal) || string.Equals(a.SortedValue, b.SortedValue, StringComparison.Ordinal))
        {
            return 100;
        }

        var sort = TokenSortRatio(a, b);
        var set = TokenSetRatio(a, b, out var sharedKeyTokens);
        if (sharedKeyTokens < 2)
        {
            return Math.Round(sort, 1);
        }

        var coverage = (double)sharedKeyTokens / Math.Max(a.KeyTokens.Count, b.KeyTokens.Count);
        return Math.Round(Math.Max(sort, set * (0.7 + (0.3 * Math.Min(1, coverage)))), 1);
    }

    /// <summary>Cheap prefilter: some pair of key words shares its first three letters (or is equal, if short).</summary>
    public static bool MayMatch(NormalizedName a, NormalizedName b)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);

        foreach (var x in a.KeyTokens)
        {
            foreach (var y in b.KeyTokens)
            {
                if (x.Length < 3 || y.Length < 3
                    ? string.Equals(x, y, StringComparison.Ordinal)
                    : x.AsSpan(0, 3).SequenceEqual(y.AsSpan(0, 3)))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static string Combine(string sect, List<string> rest)
    {
        var tail = string.Join(' ', rest);
        return sect.Length == 0 ? tail : tail.Length == 0 ? sect : sect + " " + tail;
    }

    private static bool Contains(IReadOnlyList<string> sortedTokens, string token)
    {
        foreach (var candidate in sortedTokens)
        {
            if (string.Equals(candidate, token, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private static int LongestCommonSubsequence(ReadOnlySpan<char> a, ReadOnlySpan<char> b)
    {
        if (b.Length > a.Length)
        {
            var swap = a;
            a = b;
            b = swap;
        }

        Span<int> previous = b.Length < 256 ? stackalloc int[b.Length + 1] : new int[b.Length + 1];
        Span<int> current = b.Length < 256 ? stackalloc int[b.Length + 1] : new int[b.Length + 1];

        for (var i = 1; i <= a.Length; i++)
        {
            current[0] = 0;
            for (var j = 1; j <= b.Length; j++)
            {
                current[j] = a[i - 1] == b[j - 1] ? previous[j - 1] + 1 : Math.Max(previous[j], current[j - 1]);
            }

            var row = previous;
            previous = current;
            current = row;
        }

        return previous[b.Length];
    }
}
