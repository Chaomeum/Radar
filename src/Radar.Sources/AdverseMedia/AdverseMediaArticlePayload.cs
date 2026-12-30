using Radar.Contracts;
using Radar.Sources.Classification;

namespace Radar.Sources.AdverseMedia;

/// <summary>An article and, when it was classified, its classification.</summary>
public sealed record AdverseMediaArticlePayload
{
    public required string Title { get; init; }
    public string? Outlet { get; init; }
    public string? OutletUrl { get; init; }

    /// <summary>Link as returned by the provider.</summary>
    public required string Url { get; init; }

    /// <summary>Address of the article itself.</summary>
    public string? ResolvedUrl { get; init; }

    /// <summary>Providers that returned the article (see <see cref="NewsProviders"/>).</summary>
    public IReadOnlyList<string> Providers { get; init; } = [];

    public IReadOnlyList<NewsAppearance> Appearances { get; init; } = [];

    /// <summary>Address the page was downloaded from, after the redirects.</summary>
    public string? FinalUrl { get; init; }

    public DateTimeOffset? PublishedAt { get; init; }

    /// <summary>ISO 639-1 language of the text, detected from it or, when unclear, the one of the edition.</summary>
    public required string Language { get; init; }

    /// <summary>Excerpt of the provider.</summary>
    public string? Description { get; init; }

    /// <summary>How clearly the title, the excerpt or the text mention the subject, from 0 to 1 (best sentence or line).</summary>
    public required decimal MentionScore { get; init; }

    /// <summary>One of <see cref="AdverseMediaDiscardReasons"/>; null when the article was classified.</summary>
    public string? DiscardReason { get; init; }

    /// <summary>One of <see cref="AdverseMediaTextSources.Full"/> or <see cref="AdverseMediaTextSources.Excerpt"/>; null when the article was not classified.</summary>
    public string? TextSource { get; init; }

    /// <summary>
    /// Why the page could not be used: an error of the download (e.g. <c>http_403</c> or <c>timeout</c>) or
    /// <see cref="AdverseMediaTextSources.SubjectNotInText"/>.
    /// </summary>
    public string? FetchError { get; init; }

    /// <summary>Fragments sent to the classifier.</summary>
    public IReadOnlyList<string> Snippets { get; init; } = [];

    /// <summary>Null when the article was not classified.</summary>
    public AdverseMediaClassificationPayload? Classification { get; init; }

    /// <summary>
    /// The <see cref="Radar.Sources.Classification.ClassificationKey"/> of the input sent to the classifier, so a later search of the subject can reuse
    /// <see cref="Classification"/> (ADR 0012). Null when the article was not classified.
    /// </summary>
    public string? ClassificationKey { get; init; }

    public string? ContextReviewReason { get; init; }

    /// <summary>Whether the article became a finding.</summary>
    public required bool IsFinding { get; init; }
}
