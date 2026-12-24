using Radar.Contracts;

namespace Radar.Sources.Matching;

/// <summary>A normalized name with its tokens precomputed, to compare it many times.</summary>
public sealed class NormalizedName
{
    private static readonly HashSet<string> StopWords = new(StringComparer.Ordinal)
    {
        "DE", "DEL", "LA", "LAS", "LOS", "EL", "Y", "E", "THE", "OF", "AND", "DA", "DO", "DOS", "DAS",
    };

    public NormalizedName(string value)
    {
        Value = value ?? string.Empty;
        Tokens = Value.Length == 0 ? [] : Value.Split(' ');
        SortedValue = string.Join(' ', Tokens.Order(StringComparer.Ordinal));
        DistinctTokens = [.. Tokens.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
        var keyTokens = DistinctTokens.Where(token => !StopWords.Contains(token)).ToArray();
        KeyTokens = keyTokens.Length > 0 ? keyTokens : DistinctTokens;
    }

    public string Value { get; }

    /// <summary>Tokens in their original order.</summary>
    public IReadOnlyList<string> Tokens { get; }

    /// <summary>Tokens sorted and joined, for the token sort ratio.</summary>
    public string SortedValue { get; }

    /// <summary>Distinct tokens, sorted.</summary>
    public IReadOnlyList<string> DistinctTokens { get; }

    /// <summary>Distinct tokens without connectors such as "DE" or "THE".</summary>
    public IReadOnlyList<string> KeyTokens { get; }

    public static NormalizedName For(string? name, SubjectType type) => new(NameNormalizer.Normalize(name, type));

    public bool IsStopWord(string token) => StopWords.Contains(token);

    public override string ToString() => Value;
}
