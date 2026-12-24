using Azure.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Radar.Sources.Classification;
using Radar.UnitTests.Support;

namespace Radar.UnitTests.Classification;

/// <summary>
/// The cases of foundry-v1 against the real deployment, with the configuration of the worker
/// (<c>Radar__Classification__Foundry__Endpoint</c> and <c>__Deployment</c>) and <c>DefaultAzureCredential</c> (<c>az login</c>).
/// </summary>
public sealed class FoundryEvalTests
{
    public static TheoryData<string> CaseIds => FoundryFixtures.Ids();

    [FoundryEvalTheory]
    [MemberData(nameof(CaseIds))]
    public async Task the_deployment_classifies_the_case_as_expected(string id)
    {
        var options = new ConfigurationBuilder().AddEnvironmentVariables().Build()
            .GetSection(FoundryClassifierOptions.SectionName)
            .Get<FoundryClassifierOptions>() ?? new FoundryClassifierOptions();
        Assert.True(options.IsEnabled, "Set Radar__Classification__Foundry__Enabled=true and Radar__Classification__Foundry__Endpoint to the endpoint of the Foundry account.");
        options.TimeoutSeconds = Math.Max(options.TimeoutSeconds, 120);
        var @case = FoundryFixtures.Case(id);

        using var classifier = new FoundryRiskClassifier(
            new PlainHttpClientFactory(),
            new DefaultAzureCredential(),
            Options.Create(options),
            TimeProvider.System,
            NullLogger<FoundryRiskClassifier>.Instance);
        var result = await classifier.ClassifyAsync(FoundryFixtures.Request(@case), CancellationToken.None);

        Assert.Null(result.FallbackReason);
        Assert.Empty(FoundryFixtures.Mismatches(FoundryFixtures.Expected(@case), result));
    }

    private sealed class PlainHttpClientFactory : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new() { Timeout = TimeSpan.FromMinutes(6) };
    }
}

/// <summary>A theory that runs only with <c>RADAR_FOUNDRY_EVAL=1</c>, because it calls the Foundry deployment.</summary>
public sealed class FoundryEvalTheoryAttribute : TheoryAttribute
{
    public const string Variable = "RADAR_FOUNDRY_EVAL";

    public FoundryEvalTheoryAttribute()
    {
        if (Environment.GetEnvironmentVariable(Variable) != "1")
        {
            Skip = $"Calls the Foundry deployment: run az login and set {Variable}=1.";
        }
    }
}
