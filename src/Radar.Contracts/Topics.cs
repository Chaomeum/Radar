namespace Radar.Contracts;

/// <summary>Kafka topics of Radar. The key of every message is the search id.</summary>
public static class Topics
{
    public const string SearchRequestedPrefix = "radar.search.requested.";
    public const string SearchCompleted = "radar.search.completed";
    public const string SearchFailed = "radar.search.failed";

    /// <summary>The request topic of an execution profile, e.g. <c>radar.search.requested.http</c>.</summary>
    public static string SearchRequested(ExecutionProfile profile) =>
        SearchRequestedPrefix + profile.ToString().ToLowerInvariant();

    /// <summary>Every topic Radar needs.</summary>
    public static IReadOnlyList<string> All { get; } =
    [
        SearchRequested(ExecutionProfile.Http),
        SearchRequested(ExecutionProfile.Browser),
        SearchRequested(ExecutionProfile.Python),
        SearchRequested(ExecutionProfile.Slow),
        SearchCompleted,
        SearchFailed,
    ];
}
