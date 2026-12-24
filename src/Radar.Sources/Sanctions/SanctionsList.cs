using Radar.Contracts;
using Radar.Sources.Matching;

namespace Radar.Sources.Sanctions;

/// <summary>A downloaded sanctions list, indexed for screening.</summary>
public sealed class SanctionsList
{
    private SanctionsList(string listCode, string listName, string sourceUrl, DateTimeOffset? publishedAt, DateTimeOffset retrievedAt, IReadOnlyList<IndexedSanctionsEntry> entries)
    {
        ListCode = listCode;
        ListName = listName;
        SourceUrl = sourceUrl;
        PublishedAt = publishedAt;
        RetrievedAt = retrievedAt;
        Entries = entries;
        (_tokenIndex, _documentIndex) = BuildIndexes(entries);
    }

    private readonly Dictionary<string, List<int>> _tokenIndex;
    private readonly Dictionary<string, List<int>> _documentIndex;

    public string ListCode { get; }
    public string ListName { get; }
    public string SourceUrl { get; }
    public DateTimeOffset? PublishedAt { get; }
    public DateTimeOffset RetrievedAt { get; }
    public IReadOnlyList<IndexedSanctionsEntry> Entries { get; }

    /// <summary>
    /// Positions (ascending) of the entries that can score for the subject: those sharing a key token with it, the same rule as
    /// <see cref="NameSimilarity.MayMatch"/>, plus those carrying the subject document. Lets the screener skip the rest of the list.
    /// </summary>
    internal IReadOnlyList<int> Candidates(NormalizedName name, string? document)
    {
        var found = new SortedSet<int>();
        foreach (var token in name.KeyTokens)
        {
            if (_tokenIndex.TryGetValue(KeyOf(token), out var positions))
            {
                found.UnionWith(positions);
            }
        }

        if (document is not null && _documentIndex.TryGetValue(document, out var withDocument))
        {
            found.UnionWith(withDocument);
        }

        return [.. found];
    }

    internal static string KeyOf(string token) => token.Length < 3 ? token : token[..3];

    private static (Dictionary<string, List<int>> Tokens, Dictionary<string, List<int>> Documents) BuildIndexes(IReadOnlyList<IndexedSanctionsEntry> entries)
    {
        var tokens = new Dictionary<string, List<int>>(StringComparer.Ordinal);
        var documents = new Dictionary<string, List<int>>(StringComparer.Ordinal);
        for (var i = 0; i < entries.Count; i++)
        {
            foreach (var key in entries[i].Names.SelectMany(n => n.Normalized.KeyTokens).Select(KeyOf).Distinct(StringComparer.Ordinal))
            {
                Add(tokens, key, i);
            }

            foreach (var document in entries[i].Documents)
            {
                Add(documents, document, i);
            }
        }

        return (tokens, documents);

        static void Add(Dictionary<string, List<int>> index, string key, int position)
        {
            if (!index.TryGetValue(key, out var list))
            {
                index[key] = list = [];
            }

            list.Add(position);
        }
    }

    public static SanctionsList Build(string listCode, string listName, string sourceUrl, DateTimeOffset? publishedAt, DateTimeOffset retrievedAt, IEnumerable<SanctionsEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        var indexed = entries.Select(IndexedSanctionsEntry.Create).ToList();
        return new SanctionsList(listCode, listName, sourceUrl, publishedAt, retrievedAt, indexed);
    }
}
