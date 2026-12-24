using System.Text.Json;
using Microsoft.Extensions.Logging;
using Radar.Contracts;

namespace Radar.Sources;

/// <summary>
/// Reuses, for one search, the addresses the previous result of the subject found behind the links of its notes (ADR 0012,
/// point 4), e.g. the article behind a Google News link, which costs two requests to Google to resolve. A live note reuses
/// a stored address only when its link is exactly the same. With <see cref="ReuseMode.On"/> the stored address is served
/// without resolving; with <see cref="ReuseMode.Shadow"/> the link is resolved, the live address is served and compared
/// with the stored one. Without a previous result (or in <see cref="ReuseMode.Off"/>) every link is resolved, as before.
/// </summary>
public sealed partial class ReusingLinkResolver
{
    private static readonly ReusingLinkResolver Off = new(query: null, ReuseMode.Off, []);

    private readonly SourceQuery? _query;
    private readonly ReuseMode _mode;
    private readonly Dictionary<string, string> _stored;

    private ReusingLinkResolver(SourceQuery? query, ReuseMode mode, Dictionary<string, string> stored)
    {
        _query = query;
        _mode = mode;
        _stored = stored;
    }

    /// <summary>
    /// The resolver of one search, seeded with the link and address pairs <paramref name="readPrevious"/> finds in the
    /// previous payload when the query brings one in <see cref="ReuseMode.Shadow"/> or <see cref="ReuseMode.On"/> with
    /// <paramref name="payloadSchemaVersion"/>. Only resolutions that succeeded (an absolute http or https address) are kept.
    /// A payload that cannot be read seeds nothing: reusing never blocks a search.
    /// </summary>
    /// <param name="query">The search; its <see cref="SourceQuery.Previous"/> carries the previous result.</param>
    /// <param name="payloadSchemaVersion">The payload schema version the source reads.</param>
    /// <param name="readPrevious">Reads the link and the resolved address of each note of the previous payload.</param>
    /// <param name="logger">Where an unreadable previous payload is reported.</param>
    public static ReusingLinkResolver For(
        SourceQuery query,
        int payloadSchemaVersion,
        Func<JsonElement, IEnumerable<(string? Link, string? ResolvedUrl)>> readPrevious,
        ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(readPrevious);
        ArgumentNullException.ThrowIfNull(logger);
        if (query.Previous is not { Mode: ReuseMode.Shadow or ReuseMode.On } previous || previous.PayloadSchemaVersion != payloadSchemaVersion)
        {
            return Off;
        }

        var stored = new Dictionary<string, string>(StringComparer.Ordinal);
        try
        {
            foreach (var (link, resolvedUrl) in readPrevious(previous.Payload))
            {
                if (link is not null && IsAddress(resolvedUrl))
                {
                    stored.TryAdd(link, resolvedUrl!);
                }
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogPreviousUnreadable(logger, query.Source.Code, exception.GetType().Name);
            stored.Clear();
        }

        return new ReusingLinkResolver(query, previous.Mode, stored);
    }

    /// <summary>The address behind <paramref name="link"/>: the stored one, or what <paramref name="resolve"/> finds live (null when it fails).</summary>
    public async Task<string?> ResolveAsync(string link, Func<CancellationToken, Task<string?>> resolve, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(link);
        ArgumentNullException.ThrowIfNull(resolve);
        if (_query is null)
        {
            return await resolve(cancellationToken);
        }

        var stored = _stored.GetValueOrDefault(link);
        if (stored is not null && _mode == ReuseMode.On)
        {
            ReuseMetrics.Item(_query, ReuseMetrics.Resolution, ReuseMetrics.Reused);
            return stored;
        }

        var live = await resolve(cancellationToken);
        var outcome = stored is null ? ReuseMetrics.Live : string.Equals(stored, live, StringComparison.Ordinal) ? ReuseMetrics.Reused : ReuseMetrics.Mismatch;
        ReuseMetrics.Item(_query, ReuseMetrics.Resolution, outcome);
        return live;
    }

    private static bool IsAddress(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The previous result of {Source} could not be read ({Error}); its resolved links are not reused")]
    private static partial void LogPreviousUnreadable(ILogger logger, string source, string error);
}
