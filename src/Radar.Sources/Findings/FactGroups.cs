using Radar.Contracts;
using Radar.Sources.AdverseMedia;

namespace Radar.Sources.Findings;

/// <summary>
/// Groups the items of a source that report the same fact (ADR 0015), so a fact is counted once however many agencies
/// or outlets repeat it. Deterministic: groups follow the order of their first item and keep the input order inside.
/// </summary>
public static class FactGroups
{
    /// <summary>Days apart two articles may be published and still be the same fact when their titles match.</summary>
    public const int ArticleWindowDays = 2;

    /// <summary>Same normalized title (case, accents, punctuation and spaces ignored) and same publication date.</summary>
    public static IReadOnlyList<IReadOnlyList<T>> ByTitleAndDate<T>(IEnumerable<T> items, Func<T, string?> title, Func<T, DateOnly?> date)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(title);
        ArgumentNullException.ThrowIfNull(date);

        var list = items.ToList();
        var parent = Identity(list.Count);
        var seen = new Dictionary<(string Title, DateOnly? Date), int>();
        for (var i = 0; i < list.Count; i++)
        {
            var key = NameNormalizer.Basic(title(list[i]));
            if (key.Length == 0)
            {
                continue;
            }

            if (seen.TryGetValue((key, date(list[i])), out var first))
            {
                Union(parent, first, i);
            }
            else
            {
                seen[(key, date(list[i]))] = i;
            }
        }

        return Collect(list, parent);
    }

    /// <summary>Same canonical URL, or same normalized title published at most <see cref="ArticleWindowDays"/> days apart.</summary>
    public static IReadOnlyList<IReadOnlyList<T>> ByUrlOrTitleNearDate<T>(IEnumerable<T> items, Func<T, string?> url, Func<T, string?> title, Func<T, DateTimeOffset?> date)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(url);
        ArgumentNullException.ThrowIfNull(title);
        ArgumentNullException.ThrowIfNull(date);

        var list = items.ToList();
        var parent = Identity(list.Count);
        var urls = list.Select(item => url(item) is { Length: > 0 } value ? NewsDeduplicator.UrlKey(value) : string.Empty).ToList();
        var titles = list.Select(item => NameNormalizer.Basic(title(item))).ToList();
        var days = list.Select(item => date(item) is { } value ? (int?)DateOnly.FromDateTime(value.UtcDateTime).DayNumber : null).ToList();
        for (var i = 0; i < list.Count; i++)
        {
            for (var j = i + 1; j < list.Count; j++)
            {
                var sameUrl = urls[i].Length > 0 && urls[i] == urls[j];
                var sameTitle = titles[i].Length > 0 && titles[i] == titles[j]
                    && days[i] is { } a && days[j] is { } b && Math.Abs(a - b) <= ArticleWindowDays;
                if (sameUrl || sameTitle)
                {
                    Union(parent, i, j);
                }
            }
        }

        return Collect(list, parent);
    }

    private static int[] Identity(int count) => [.. Enumerable.Range(0, count)];

    private static int Find(int[] parent, int index)
    {
        while (parent[index] != index)
        {
            parent[index] = parent[parent[index]];
            index = parent[index];
        }

        return index;
    }

    // The smaller index stays the root so the first item of each group is its representative.
    private static void Union(int[] parent, int a, int b)
    {
        var rootA = Find(parent, a);
        var rootB = Find(parent, b);
        if (rootA != rootB)
        {
            parent[Math.Max(rootA, rootB)] = Math.Min(rootA, rootB);
        }
    }

    private static List<IReadOnlyList<T>> Collect<T>(List<T> list, int[] parent)
    {
        var groups = new SortedDictionary<int, List<T>>();
        for (var i = 0; i < list.Count; i++)
        {
            var root = Find(parent, i);
            if (!groups.TryGetValue(root, out var members))
            {
                groups[root] = members = [];
            }

            members.Add(list[i]);
        }

        return [.. groups.Values.Select(members => (IReadOnlyList<T>)members)];
    }
}
