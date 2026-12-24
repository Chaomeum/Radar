using Radar.Contracts;

namespace Radar.Sources.Classification;

/// <summary>
/// Decides, by meaning, whether a news article is about the subject and whether it is adverse.
/// The default implementation uses the risk taxonomy of the database; the Azure AI Foundry one is enabled by configuration.
/// </summary>
public interface IRiskClassifier
{
    /// <summary>Version stored in <c>findings.classifier_version</c>, e.g. <c>taxonomy-v1</c> or <c>foundry-v1</c>.</summary>
    string Version { get; }

    /// <summary>Classifies one article. Implementations do not throw for content problems; they fall back instead.</summary>
    Task<RiskClassification> ClassifyAsync(RiskClassificationRequest request, CancellationToken cancellationToken);
}
