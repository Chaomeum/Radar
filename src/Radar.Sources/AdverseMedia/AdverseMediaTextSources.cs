using Radar.Contracts;
using Radar.Sources.Classification;

namespace Radar.Sources.AdverseMedia;

/// <summary>What the classifier read besides the title of an article.</summary>
public static class AdverseMediaTextSources
{
    /// <summary>The fragments of the text of the article that mention the subject.</summary>
    public const string Full = "full";

    /// <summary>The excerpt of the provider, because the page could not be used (see <see cref="AdverseMediaArticlePayload.FetchError"/>).</summary>
    public const string Excerpt = "excerpt";

    /// <summary>The page was downloaded but its text does not mention the subject (only the title or the excerpt do).</summary>
    public const string SubjectNotInText = "subject_not_in_text";
}
