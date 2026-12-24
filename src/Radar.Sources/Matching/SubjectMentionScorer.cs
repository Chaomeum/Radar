using System.Text.RegularExpressions;
using Radar.Contracts;

namespace Radar.Sources.Matching;

/// <summary>
/// How clearly a text mentions the subject, from 0 to 1, and which fragments of the text do.
/// Every sentence or line is scored on its own, and the words of the name found in it count only when they fit in
/// (words of the name + <see cref="WindowSlack"/>) consecutive positions, in any order, because listings write
/// "SURNAMES NAMES". A name scattered over the rows of a listing therefore scores 0.
/// </summary>
public static partial class SubjectMentionScorer
{
    /// <summary>Positions a window has beyond the words of the name.</summary>
    public const int WindowSlack = 2;

    /// <summary>Fragments sent to the classifier per article.</summary>
    public const int MaxSnippets = 5;

    /// <summary>Characters per fragment.</summary>
    public const int MaxSnippetLength = 400;

    private const double SimilarTokenRatio = 85;
    private const int ExcerptLead = 120;

    /// <summary>
    /// The score of the best window of <paramref name="text"/>: 1 when the normalized name appears as written
    /// ("Constructora Andina S.A.C." in "…CONSTRUCTORA ANDINA SAC…"); otherwise the share of the key words of the name
    /// found together, allowing small spelling differences. A person needs at least two of their names together.
    /// </summary>
    public static decimal Score(string subjectName, SubjectType type, string? text) =>
        Find(subjectName, type, text, minScore: 1, maxSnippets: 0).Score;

    /// <summary>The fragments of <paramref name="text"/> whose window reaches <paramref name="minScore"/>.</summary>
    public static IReadOnlyList<string> Snippets(
        string subjectName,
        SubjectType type,
        string? text,
        decimal minScore,
        int maxSnippets = MaxSnippets,
        int maxLength = MaxSnippetLength) =>
        Find(subjectName, type, text, minScore, maxSnippets, maxLength).Snippets;

    /// <summary>
    /// The score of the best window and the sentences or lines that reach <paramref name="minScore"/>: the best
    /// <paramref name="maxSnippets"/>, in the order of the text, each cut to <paramref name="maxLength"/> characters
    /// around the name.
    /// </summary>
    public static SubjectMentions Find(
        string subjectName,
        SubjectType type,
        string? text,
        decimal minScore,
        int maxSnippets = MaxSnippets,
        int maxLength = MaxSnippetLength)
    {
        var subject = NormalizedName.For(subjectName, type);
        if (subject.Tokens.Count == 0 || string.IsNullOrWhiteSpace(text))
        {
            return SubjectMentions.None;
        }

        var threshold = Math.Max(minScore, 0.001m);
        var best = 0m;
        var candidates = new List<(int Index, decimal Score, string Snippet)>();
        var index = 0;
        foreach (var segment in Segments(text))
        {
            var mention = Evaluate(subject, type, Tokenize(segment));
            best = Math.Max(best, mention.Score);
            if (maxSnippets > 0 && mention.Score >= threshold)
            {
                candidates.Add((index, mention.Score, Excerpt(segment, mention.Offset, maxLength)));
            }

            index++;
        }

        if (candidates.Count == 0)
        {
            return new SubjectMentions(best, []);
        }

        var snippets = candidates
            .DistinctBy(candidate => candidate.Snippet, StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(candidate => candidate.Score)
            .ThenBy(candidate => candidate.Index)
            .Take(maxSnippets)
            .OrderBy(candidate => candidate.Index)
            .Select(candidate => candidate.Snippet)
            .ToList();

        return new SubjectMentions(best, snippets);
    }

    /// <summary>Cuts a text at a word boundary and adds an ellipsis.</summary>
    public static string Shorten(string text, int maxLength)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (text.Length <= maxLength)
        {
            return text;
        }

        var cut = text.LastIndexOf(' ', Math.Max(0, maxLength - 1));
        return string.Concat(text.AsSpan(0, cut > maxLength / 2 ? cut : maxLength - 1).TrimEnd(), "…");
    }

    /// <summary>The sentences and lines of a text, with their spaces collapsed.</summary>
    public static IEnumerable<string> Segments(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        foreach (var part in SentenceBreak().Split(text))
        {
            var segment = string.Join(' ', part.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
            if (segment.Length > 0)
            {
                yield return segment;
            }
        }
    }

    private static Mention Evaluate(NormalizedName subject, SubjectType type, Token[] tokens)
    {
        if (tokens.Length == 0)
        {
            return default;
        }

        var sequenceStart = SequenceStart(tokens, subject.Tokens);
        if (sequenceStart >= 0)
        {
            return new Mention(1, tokens[sequenceStart].Offset);
        }

        var keys = subject.KeyTokens;
        var hits = new List<(int Position, int Key)>();
        for (var position = 0; position < tokens.Length; position++)
        {
            for (var key = 0; key < keys.Count; key++)
            {
                if (IsSimilar(keys[key], tokens[position].Value))
                {
                    hits.Add((position, key));
                }
            }
        }

        var window = subject.Tokens.Count + WindowSlack;
        var counts = new int[keys.Count];
        var distinct = 0;
        var best = 0;
        var bestStart = 0;
        var start = 0;
        foreach (var hit in hits)
        {
            if (counts[hit.Key]++ == 0)
            {
                distinct++;
            }

            while (hit.Position - hits[start].Position >= window)
            {
                if (--counts[hits[start].Key] == 0)
                {
                    distinct--;
                }

                start++;
            }

            if (distinct > best)
            {
                best = distinct;
                bestStart = hits[start].Position;
            }
        }

        var required = type == SubjectType.Person ? Math.Min(2, keys.Count) : 1;
        return best < required
            ? default
            : new Mention(Math.Round((decimal)best / keys.Count, 3), tokens[bestStart].Offset);
    }

    private static Token[] Tokenize(string segment)
    {
        var tokens = new List<Token>();
        foreach (Match word in Word().Matches(segment))
        {
            foreach (var token in NameNormalizer.Tokens(word.Value))
            {
                tokens.Add(new Token(token, word.Index));
            }
        }

        return [.. tokens];
    }

    private static string Excerpt(string segment, int offset, int maxLength)
    {
        if (segment.Length <= maxLength)
        {
            return segment;
        }

        var lead = Math.Min(ExcerptLead, maxLength / 3);
        if (offset <= lead)
        {
            return Shorten(segment, maxLength);
        }

        var from = segment.LastIndexOf(' ', offset - lead);
        var tail = segment[(from < 0 ? offset - lead : from + 1)..];
        return string.Concat("…", Shorten(tail, maxLength - 1));
    }

    private static bool IsSimilar(string key, string token)
    {
        if (string.Equals(key, token, StringComparison.Ordinal))
        {
            return true;
        }

        if (key.Length < 4 || token.Length < 4
            || 200.0 * Math.Min(key.Length, token.Length) / (key.Length + token.Length) < SimilarTokenRatio)
        {
            return false;
        }

        return NameSimilarity.Ratio(key, token) >= SimilarTokenRatio;
    }

    private static int SequenceStart(Token[] tokens, IReadOnlyList<string> sequence)
    {
        for (var start = 0; start + sequence.Count <= tokens.Length; start++)
        {
            var matches = true;
            for (var i = 0; i < sequence.Count && matches; i++)
            {
                matches = string.Equals(tokens[start + i].Value, sequence[i], StringComparison.Ordinal);
            }

            if (matches)
            {
                return start;
            }
        }

        return -1;
    }

    [GeneratedRegex(@"(?<=[a-záéíóúüñ0-9\)""»”][\.\!\?;])\s+(?=[A-ZÁÉÍÓÚÜÑ¿¡""«“])|[\r\n]+")]
    private static partial Regex SentenceBreak();

    [GeneratedRegex(@"\S+")]
    private static partial Regex Word();

    private readonly record struct Token(string Value, int Offset);

    private readonly record struct Mention(decimal Score, int Offset);
}
