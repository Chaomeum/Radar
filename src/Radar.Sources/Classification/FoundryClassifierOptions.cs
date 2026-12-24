namespace Radar.Sources.Classification;

/// <summary>
/// Risk classifier on a model deployment of Azure AI Foundry (section <c>Radar:Classification:Foundry</c>).
/// It is off until <see cref="Enabled"/> is true and <see cref="Endpoint"/> is set; authentication is only Entra ID (<c>DefaultAzureCredential</c>), never API keys.
/// </summary>
public sealed class FoundryClassifierOptions
{
    public const string SectionName = "Radar:Classification:Foundry";

    /// <summary>Endpoint of the AI Services account, e.g. <c>https://usedpfvpfvaif01.cognitiveservices.azure.com/</c>.</summary>
    public string? Endpoint { get; set; }

    /// <summary>Name of the model deployment.</summary>
    public string Deployment { get; set; } = "radar";

    /// <summary>Audience of the Entra ID token.</summary>
    public string Scope { get; set; } = "https://cognitiveservices.azure.com/.default";

    /// <summary>Maximum time of one classification; after it, the taxonomy classifier is used.</summary>
    public int TimeoutSeconds { get; set; } = 30;

    /// <summary>Includes the reasoning tokens; foundry-v1 was tested with 4000.</summary>
    public int MaxOutputTokens { get; set; } = 4000;

    /// <summary>Reasoning effort for reasoning models (<c>low</c>, <c>medium</c>, <c>high</c>); empty does not send it.</summary>
    public string? ReasoningEffort { get; set; }

    /// <summary>Switch of the classifier; it is off by default so the taxonomy classifier is used even if an endpoint is set.</summary>
    public bool Enabled { get; set; }

    public bool IsEnabled => Enabled && !string.IsNullOrWhiteSpace(Endpoint);
}
