using System.Text.Json;
using Microsoft.Extensions.Logging;
using Radar.Contracts;

namespace Radar.Sources.Classification;

/// <summary>
/// Decorator of <see cref="IRiskClassifier"/> for one search that reuses the classifications of the previous result of the
/// subject (ADR 0012, point 4). A stored classification is reusable when its <see cref="ClassificationKey"/> matches the one
/// of the request and the five years of the criteria, counted from its <see cref="RiskClassification.EventDate"/> or else
/// from the publication date, do not end between the previous search and this one. With <see cref="ReuseMode.On"/> it is
/// served without calling the classifier; with <see cref="ReuseMode.Shadow"/> the classifier is called, its answer is served
/// and compared with the stored one. Each source only supplies how to read its classifications from its previous payload.
/// </summary>
public sealed partial class ReusingRiskClassifier : IRiskClassifier
{
    /// <summary>The criteria of the taxonomy count five years up to the screening date.</summary>
    private const int YearsCounted = 5;

    private readonly IRiskClassifier _inner;
    private readonly SourceQuery _query;
    private readonly ReuseMode _mode;
    private readonly DateOnly _previousSearchDate;
    private readonly Dictionary<string, RiskClassification> _stored;

    private ReusingRiskClassifier(IRiskClassifier inner, SourceQuery query, ReuseMode mode, DateOnly previousSearchDate, Dictionary<string, RiskClassification> stored)
    {
        _inner = inner;
        _query = query;
        _mode = mode;
        _previousSearchDate = previousSearchDate;
        _stored = stored;
    }

    public string Version => _inner.Version;

    /// <summary>
    /// The classifier of one search: <paramref name="inner"/> itself when the query brings no previous result in
    /// <see cref="ReuseMode.Shadow"/> or <see cref="ReuseMode.On"/>, or one of another payload schema; otherwise the decorator,
    /// seeded with the classifications <paramref name="readPrevious"/> finds in the previous payload. A payload that cannot be
    /// read seeds nothing: reusing never blocks a search. Stored classifications of a fallback classifier are not reused.
    /// </summary>
    /// <param name="inner">The configured classifier.</param>
    /// <param name="query">The search; its <see cref="SourceQuery.Previous"/> carries the previous result.</param>
    /// <param name="payloadSchemaVersion">The payload schema version the source reads.</param>
    /// <param name="readPrevious">Reads the classification key and the classification of each note of the previous payload.</param>
    /// <param name="logger">Where an unreadable previous payload is reported.</param>
    public static IRiskClassifier For(
        IRiskClassifier inner,
        SourceQuery query,
        int payloadSchemaVersion,
        Func<JsonElement, IEnumerable<(string? Key, RiskClassification? Classification)>> readPrevious,
        ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(inner);
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(readPrevious);
        ArgumentNullException.ThrowIfNull(logger);
        if (query.Previous is not { Mode: ReuseMode.Shadow or ReuseMode.On } previous || previous.PayloadSchemaVersion != payloadSchemaVersion)
        {
            return inner;
        }

        var stored = new Dictionary<string, RiskClassification>(StringComparer.Ordinal);
        try
        {
            foreach (var (key, classification) in readPrevious(previous.Payload))
            {
                if (key is not null && classification is { FallbackReason: null })
                {
                    stored.TryAdd(key, classification);
                }
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogPreviousUnreadable(logger, query.Source.Code, exception.GetType().Name);
            stored.Clear();
        }

        return new ReusingRiskClassifier(inner, query, previous.Mode, DateOnly.FromDateTime(previous.RetrievedAt.UtcDateTime), stored);
    }

    public async Task<RiskClassification> ClassifyAsync(RiskClassificationRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var reusable = _stored.TryGetValue(ClassificationKey.Compute(request, _inner.Version), out var stored)
            && !CrossesYearsCounted(stored.EventDate, request.Article.PublishedAt, _previousSearchDate, request.ScreeningDate)
                ? stored
                : null;
        if (reusable is not null && _mode == ReuseMode.On)
        {
            ReuseMetrics.Item(_query, ReuseMetrics.Classification, ReuseMetrics.Reused);
            return reusable;
        }

        var live = await _inner.ClassifyAsync(request, cancellationToken);
        var outcome = reusable is null ? ReuseMetrics.Live : SameVerdict(reusable, live) ? ReuseMetrics.Reused : ReuseMetrics.Mismatch;
        ReuseMetrics.Item(_query, ReuseMetrics.Classification, outcome);
        return live;
    }

    /// <summary>
    /// Whether the five years counted from the facts (or, without their date, from the publication) end on or after the
    /// previous search and before this one: then a criterion "in the last five years" may no longer hold. Without any date
    /// there is no limit to cross.
    /// </summary>
    internal static bool CrossesYearsCounted(DateOnly? eventDate, DateTimeOffset? publishedAt, DateOnly previousSearchDate, DateOnly screeningDate)
    {
        var from = eventDate ?? (publishedAt is { } published ? DateOnly.FromDateTime(published.UtcDateTime) : null);
        if (from is not { } start)
        {
            return false;
        }

        var end = start.AddYears(YearsCounted);
        return previousSearchDate <= end && end < screeningDate;
    }

    /// <summary>The verdict, without the wording: the summary and the quote of a model may change while the verdict holds.</summary>
    private static bool SameVerdict(RiskClassification stored, RiskClassification live) =>
        stored.IsAboutSubject == live.IsAboutSubject
        && stored.IsAdverse == live.IsAdverse
        && stored.Relevance == live.Relevance
        && stored.Involvement == live.Involvement
        && stored.EventDate == live.EventDate
        && stored.Categories.OrderBy(category => category.Code, StringComparer.Ordinal)
            .SequenceEqual(live.Categories.OrderBy(category => category.Code, StringComparer.Ordinal));

    [LoggerMessage(Level = LogLevel.Warning, Message = "The previous result of {Source} could not be read ({Error}); its classifications are not reused")]
    private static partial void LogPreviousUnreadable(ILogger logger, string source, string error);
}
