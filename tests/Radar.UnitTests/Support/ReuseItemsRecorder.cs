using System.Diagnostics.Metrics;
using Radar.Sources;

namespace Radar.UnitTests.Support;

/// <summary>Records the <c>radar.reuse.items</c> measurements of one source, so tests running in parallel do not see each other.</summary>
internal sealed class ReuseItemsRecorder : IDisposable
{
    private readonly MeterListener _listener = new();
    private readonly List<(string Kind, string Outcome)> _items = [];

    public ReuseItemsRecorder(string sourceCode)
    {
        _listener.InstrumentPublished = (instrument, listener) =>
        {
            if (instrument.Meter.Name == ReuseMetrics.MeterName && instrument.Name == ReuseMetrics.ItemsInstrument)
            {
                listener.EnableMeasurementEvents(instrument);
            }
        };
        _listener.SetMeasurementEventCallback<long>((_, value, tags, _) =>
        {
            var values = new Dictionary<string, string?>(StringComparer.Ordinal);
            foreach (var tag in tags)
            {
                values[tag.Key] = tag.Value as string;
            }

            if (values.GetValueOrDefault("source") == sourceCode)
            {
                lock (_items)
                {
                    for (var i = 0; i < value; i++)
                    {
                        _items.Add((values.GetValueOrDefault("kind") ?? string.Empty, values.GetValueOrDefault("outcome") ?? string.Empty));
                    }
                }
            }
        });
        _listener.Start();
    }

    public IReadOnlyList<(string Kind, string Outcome)> Items
    {
        get
        {
            lock (_items)
            {
                return [.. _items];
            }
        }
    }

    public void Dispose() => _listener.Dispose();
}
