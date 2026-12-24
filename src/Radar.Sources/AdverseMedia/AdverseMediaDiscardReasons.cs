using Radar.Contracts;
using Radar.Sources.Classification;

namespace Radar.Sources.AdverseMedia;

/// <summary>Why an article was not classified.</summary>
public static class AdverseMediaDiscardReasons
{
    /// <summary>Neither the title, nor the excerpt, nor the text of the article mention the subject.</summary>
    public const string SubjectNotMentioned = "subject_not_mentioned";

    /// <summary>Beyond <c>maxClassifications</c>.</summary>
    public const string ClassificationLimit = "classification_limit";
}
