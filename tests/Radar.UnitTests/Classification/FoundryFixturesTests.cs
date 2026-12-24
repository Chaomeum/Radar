using System.Text.Encodings.Web;
using System.Text.Json;
using Radar.Sources.Classification;
using Radar.Sources.Matching;
using Radar.UnitTests.Support;

namespace Radar.UnitTests.Classification;

/// <summary>The cases of foundry-v1 without calling Foundry.</summary>
public sealed class FoundryFixturesTests
{
    /// <summary><c>minMentionScore</c> of AM in the catalog.</summary>
    private const decimal MinMentionScore = 0.5m;

    private static readonly JsonSerializerOptions InputJson = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public static TheoryData<string> CaseIds => FoundryFixtures.Ids();

    [Theory]
    [MemberData(nameof(CaseIds))]
    public void the_model_gets_the_input_of_the_case(string id)
    {
        var @case = FoundryFixtures.Case(id);

        var input = FoundryRiskClassifier.BuildInput(FoundryFixtures.Request(@case));

        Assert.Equal(@case["input"]!.ToJsonString(InputJson), input);
    }

    [Theory]
    [MemberData(nameof(CaseIds))]
    public void the_article_of_the_case_passes_the_prefilter_of_adverse_media(string id)
    {
        var request = FoundryFixtures.Request(FoundryFixtures.Case(id));
        var text = string.Join('\n', request.Article.Snippets.Prepend(request.Article.Title));

        Assert.InRange(SubjectMentionScorer.Score(request.Subject.Name, request.Subject.Type, text), MinMentionScore, 1m);
    }

    [Fact]
    public void the_answer_of_the_model_to_case_1_is_what_the_case_expects()
    {
        var @case = FoundryFixtures.Case("1");
        var output = @case["playgroundOutput"]!.AsObject();
        using var harness = new FoundryHarness(_ => throw new InvalidOperationException("Foundry is not called."));

        var result = harness.Classifier.Parse(FoundryFixtures.Request(@case), FoundryHarness.CompletedBody(output.ToJsonString()));

        Assert.Null(result.FallbackReason);
        Assert.Equal(FoundryFixtures.PromptVersion, result.ClassifierVersion);
        Assert.Empty(FoundryFixtures.Mismatches(FoundryFixtures.Expected(@case), result));
        Assert.Null(result.EventDate);
        Assert.Equal((string?)output["summary"], result.Summary);
        Assert.Equal((string?)output["evidenceQuote"], result.EvidenceQuote);
    }

    [Fact]
    public void foundry_v1_can_return_every_category_of_the_catalog_except_opaque_ownership()
    {
        var catalog = SeedTaxonomy.Categories
            .Where(category => category.Code != "OpaqueOwnership")
            .Select(category => KeyValuePair.Create(category.Code, category.Number))
            .OrderBy(pair => pair.Key, StringComparer.Ordinal)
            .ToArray();

        Assert.Equal(14, SeedTaxonomy.Categories.Count);
        Assert.Equal(catalog, FoundryRiskClassifier.CategoryNumbers.OrderBy(pair => pair.Key, StringComparer.Ordinal).ToArray());
    }
}
