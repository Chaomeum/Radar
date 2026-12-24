using System.Diagnostics.Metrics;

namespace Radar.Sources;

/// <summary>
/// Counts what the sources reuse from the previous result of the subject (ADR 0012, point 4), so the savings of provider
/// and model calls, and the differences found in shadow mode, show up on a dashboard. The meter name starts with
/// <c>ForensicHub.</c>, so the chassis exports it.
/// </summary>
public static class ReuseMetrics
{
    /// <summary>The name of the meter.</summary>
    public const string MeterName = "ForensicHub.Radar.Reuse";

    /// <summary>The counter of reusable items, tagged with <c>source</c>, <c>kind</c> and <c>outcome</c>.</summary>
    public const string ItemsInstrument = "radar.reuse.items";

    /// <summary>Kind of item: the classification of a note.</summary>
    public const string Classification = "classification";

    /// <summary>Kind of item: the address behind the link of a note (e.g. a Google News link).</summary>
    public const string Resolution = "resolution";

    /// <summary>Outcome: the stored item was served (mode On) or, in shadow mode, would have been and agreed with the live one.</summary>
    public const string Reused = "reused";

    /// <summary>Outcome: nothing stored could be reused, so the item was obtained live.</summary>
    public const string Live = "live";

    /// <summary>Outcome: in shadow mode, the stored item differed from the live one that was served.</summary>
    public const string Mismatch = "mismatch";

    private static readonly Meter Meter = new(MeterName);

    private static readonly Counter<long> ItemsCounter = Meter.CreateCounter<long>(
        ItemsInstrument,
        description: "Items of a search (e.g. classifications of notes) reused from the previous result of the subject, obtained live, or found different in shadow mode.");

    /// <summary>Counts one item of a search, in the metric and in <see cref="SourceQuery.Reuse"/>.</summary>
    /// <param name="query">The search; its source code tags the metric.</param>
    /// <param name="kind">The kind of item, e.g. <see cref="Classification"/>.</param>
    /// <param name="outcome">One of <see cref="Reused"/>, <see cref="Live"/> or <see cref="Mismatch"/>.</param>
    public static void Item(SourceQuery query, string kind, string outcome)
    {
        ArgumentNullException.ThrowIfNull(query);
        query.Reuse.Add(kind, outcome);
        ItemsCounter.Add(
            1,
            new KeyValuePair<string, object?>("source", query.Source.Code),
            new KeyValuePair<string, object?>("kind", kind),
            new KeyValuePair<string, object?>("outcome", outcome));
    }
}
