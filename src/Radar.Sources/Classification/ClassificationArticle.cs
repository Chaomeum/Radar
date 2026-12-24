using Radar.Contracts;

namespace Radar.Sources.Classification;

/// <summary>The article: title, outlet, date, URL and only the fragments that mention the subject.</summary>
public sealed record ClassificationArticle
{
    public required string Title { get; init; }
    public string? Outlet { get; init; }
    public DateTimeOffset? PublishedAt { get; init; }
    public string? Url { get; init; }

    /// <summary>ISO 639-1 language of the edition where it was found, e.g. <c>es</c>.</summary>
    public string? Language { get; init; }

    /// <summary>Fragments of the text that mention the subject (the title is not repeated here).</summary>
    public IReadOnlyList<string> Snippets { get; init; } = [];
}
