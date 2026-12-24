using Radar.Sources.Classification;

namespace Radar.UnitTests.Support;

/// <summary>A classifier that answers with another one (by default the taxonomy one) and counts how often it was called.</summary>
internal sealed class CountingRiskClassifier(Func<RiskClassificationRequest, RiskClassification>? classify = null) : IRiskClassifier
{
    private int _calls;

    public int Calls => Volatile.Read(ref _calls);

    public string Version => TaxonomyRiskClassifier.ClassifierVersion;

    public Task<RiskClassification> ClassifyAsync(RiskClassificationRequest request, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _calls);
        return Task.FromResult(classify is null ? TaxonomyRiskClassifier.Classify(request) : classify(request));
    }
}
