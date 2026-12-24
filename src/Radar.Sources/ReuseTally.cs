using System.Collections.Concurrent;

namespace Radar.Sources;

/// <summary>
/// The items one search reused from the previous result of the subject, obtained live or found different in shadow mode,
/// by kind and outcome (the same as the <c>radar.reuse.items</c> metric), so the worker can log them when the search ends.
/// Safe to count from parallel work.
/// </summary>
public sealed class ReuseTally
{
    private readonly ConcurrentDictionary<(string Kind, string Outcome), int> _counts = new();

    /// <summary>Counts one item.</summary>
    public void Add(string kind, string outcome) => _counts.AddOrUpdate((kind, outcome), 1, (_, count) => count + 1);

    /// <summary>How many items of <paramref name="kind"/> ended with <paramref name="outcome"/>.</summary>
    public int Count(string kind, string outcome) => _counts.GetValueOrDefault((kind, outcome));
}
