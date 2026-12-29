using System.Globalization;

namespace Radar.Sources.AdverseMedia;

/// <summary>
/// Date windows of a news search. Google News answers about 100 items per query and favours the recent ones, so a
/// lookback longer than a few months is searched as several queries, one per window, each with <c>after:</c> and
/// <c>before:</c>; the candidates are then taken from every window in turn, so the caps do not keep only the last weeks.
/// </summary>
internal static class NewsDateWindows
{
    /// <summary>Most windows of a search, to bound the queries a subject costs.</summary>
    public const int MaxWindows = 12;

    /// <summary>
    /// The windows that cover the <paramref name="lookbackDays"/> before <paramref name="today"/> (both included), the
    /// most recent first; none when <paramref name="windowDays"/> is 0.
    /// </summary>
    public static IReadOnlyList<(DateOnly From, DateOnly To)> Split(DateOnly today, int lookbackDays, int windowDays)
    {
        if (windowDays <= 0 || lookbackDays <= 0)
        {
            return [];
        }

        var start = today.AddDays(-lookbackDays);
        var span = lookbackDays + 1;
        var count = Math.Clamp((span + windowDays - 1) / windowDays, 1, MaxWindows);
        var width = (span + count - 1) / count;
        return [.. Enumerable.Range(0, count).Select(index =>
        {
            var to = today.AddDays(-index * width);
            var from = index == count - 1 ? start : to.AddDays(1 - width);
            return (from < start ? start : from, to);
        })];
    }

    /// <summary>The query restricted to the window; <c>before:</c> is exclusive, so it gets the day after.</summary>
    public static string GoogleQuery(string query, (DateOnly From, DateOnly To) window) =>
        string.Create(CultureInfo.InvariantCulture, $"{query} after:{window.From:yyyy-MM-dd} before:{window.To.AddDays(1):yyyy-MM-dd}");

    /// <summary>
    /// The items, already in order of preference, taken from every window in turn (the most recent first, then the
    /// undated ones); the ones that mention the subject go before the rest. Without windows the order is kept.
    /// </summary>
    public static IEnumerable<T> Interleave<T>(IEnumerable<T> items, IReadOnlyList<(DateOnly From, DateOnly To)> windows, Func<T, DateTimeOffset?> date, Func<T, bool> mentions)
    {
        ArgumentNullException.ThrowIfNull(items);
        return items
            .Select(item => (Item: item, Mentions: mentions(item), Window: WindowOf(windows, date(item))))
            .GroupBy(entry => (entry.Mentions, entry.Window))
            .SelectMany(group => group.Select((entry, rank) => (entry.Item, entry.Mentions, entry.Window, Rank: rank)))
            .OrderByDescending(entry => entry.Mentions)
            .ThenBy(entry => entry.Rank)
            .ThenBy(entry => entry.Window)
            .Select(entry => entry.Item);
    }

    private static int WindowOf(IReadOnlyList<(DateOnly From, DateOnly To)> windows, DateTimeOffset? date)
    {
        if (windows.Count == 0)
        {
            return 0;
        }

        if (date is not { } published)
        {
            return windows.Count;
        }

        var day = DateOnly.FromDateTime(published.UtcDateTime);
        for (var index = 0; index < windows.Count; index++)
        {
            if (day >= windows[index].From)
            {
                return index;
            }
        }

        return windows.Count;
    }
}
