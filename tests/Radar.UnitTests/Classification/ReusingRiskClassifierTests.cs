using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Radar.Contracts;
using Radar.Sources;
using Radar.Sources.Classification;
using Radar.UnitTests.Support;

namespace Radar.UnitTests.Classification;

public sealed class ReusingRiskClassifierTests
{
    private static readonly JsonElement EmptyObject = JsonSerializer.SerializeToElement(new { });
    private static readonly DateTimeOffset PreviousSearch = new(2026, 11, 1, 15, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 11, 30);

    private static readonly IReadOnlyList<RiskCategoryDescriptor> Taxonomy =
        [ClassificationRequests.Category(7, "CorruptionFraud", "Corruption", Severities.High, ("es", "soborno"))];

    private static readonly RiskClassificationRequest Article = ClassificationRequests.For(
        ClassificationRequests.Andina,
        "Fiscalía investiga a Constructora Andina por soborno",
        Taxonomy,
        ["Constructora Andina habría pagado un soborno."]);

    private static readonly RiskClassificationRequest Request = Article with { ScreeningDate = Today };

    private static readonly string Key = ClassificationKey.Compute(Request, TaxonomyRiskClassifier.ClassifierVersion);

    [Fact]
    public async Task with_mode_on_a_matching_classification_is_served_without_calling_the_classifier()
    {
        var source = NewSource();
        using var recorder = new ReuseItemsRecorder(source);
        var inner = new CountingRiskClassifier();
        var classifier = Reusing(inner, source, ReuseMode.On, Stored());

        var classification = await classifier.ClassifyAsync(Request, CancellationToken.None);

        Assert.Equal(0, inner.Calls);
        Assert.Equal("stored", classification.Summary);
        Assert.Equal([(ReuseMetrics.Classification, ReuseMetrics.Reused)], recorder.Items);
    }

    [Fact]
    public async Task with_mode_shadow_the_live_classification_is_served_and_a_difference_counts_as_a_mismatch()
    {
        var source = NewSource();
        using var recorder = new ReuseItemsRecorder(source);
        var inner = new CountingRiskClassifier();
        var classifier = Reusing(inner, source, ReuseMode.Shadow, Stored());

        var classification = await classifier.ClassifyAsync(Request, CancellationToken.None);

        Assert.Equal(1, inner.Calls);
        Assert.NotEqual("stored", classification.Summary);
        Assert.Equal([(ReuseMetrics.Classification, ReuseMetrics.Mismatch)], recorder.Items);
    }

    [Fact]
    public async Task with_mode_shadow_the_same_verdict_counts_as_reused_even_if_the_wording_differs()
    {
        var source = NewSource();
        using var recorder = new ReuseItemsRecorder(source);
        var inner = new CountingRiskClassifier(_ => Stored() with { Summary = "live", EvidenceQuote = "other quote" });
        var classifier = Reusing(inner, source, ReuseMode.Shadow, Stored());

        var classification = await classifier.ClassifyAsync(Request, CancellationToken.None);

        Assert.Equal(1, inner.Calls);
        Assert.Equal("live", classification.Summary);
        Assert.Equal([(ReuseMetrics.Classification, ReuseMetrics.Reused)], recorder.Items);
    }

    [Theory]
    [InlineData("2021-11-15", null, false)]
    [InlineData(null, "2021-11-20", false)]
    [InlineData("2021-12-15", null, true)]
    [InlineData("2021-10-15", null, true)]
    [InlineData(null, null, true)]
    public async Task a_classification_whose_five_years_end_between_the_two_searches_is_classified_again(string? eventDate, string? publishedOn, bool reused)
    {
        var source = NewSource();
        using var recorder = new ReuseItemsRecorder(source);
        var inner = new CountingRiskClassifier();
        var stored = Stored() with { EventDate = eventDate is null ? null : DateOnly.Parse(eventDate, CultureInfo.InvariantCulture) };
        var request = Request with
        {
            Article = Request.Article with
            {
                PublishedAt = publishedOn is null ? null : new DateTimeOffset(DateOnly.Parse(publishedOn, CultureInfo.InvariantCulture).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero),
            },
        };
        var key = ClassificationKey.Compute(request, TaxonomyRiskClassifier.ClassifierVersion);
        var classifier = ReusingRiskClassifier.For(inner, Query(source, Previous(ReuseMode.On)), 1, _ => [(key, stored)], NullLogger.Instance);

        await classifier.ClassifyAsync(request, CancellationToken.None);

        Assert.Equal(reused ? 0 : 1, inner.Calls);
        Assert.Equal([(ReuseMetrics.Classification, reused ? ReuseMetrics.Reused : ReuseMetrics.Live)], recorder.Items);
    }

    [Fact]
    public async Task a_classification_with_another_key_is_classified_live()
    {
        var source = NewSource();
        using var recorder = new ReuseItemsRecorder(source);
        var inner = new CountingRiskClassifier();
        var classifier = Reusing(inner, source, ReuseMode.On, Stored());
        var other = Request with { Article = Request.Article with { Snippets = ["Constructora Andina fue absuelta."] } };

        await classifier.ClassifyAsync(other, CancellationToken.None);

        Assert.Equal(1, inner.Calls);
        Assert.Equal([(ReuseMetrics.Classification, ReuseMetrics.Live)], recorder.Items);
    }

    [Fact]
    public async Task a_classification_stored_by_taxonomy_v1_is_not_reused_by_the_current_version()
    {
        var source = NewSource();
        var inner = new CountingRiskClassifier();
        var v1Key = ClassificationKey.Compute(Request, "taxonomy-v1");
        var classifier = ReusingRiskClassifier.For(inner, Query(source, Previous(ReuseMode.On)), 1, _ => [(v1Key, Stored())], NullLogger.Instance);

        await classifier.ClassifyAsync(Request, CancellationToken.None);

        Assert.Equal(1, inner.Calls);
    }

    [Fact]
    public async Task a_stored_fallback_classification_is_never_reused()
    {
        var source = NewSource();
        var inner = new CountingRiskClassifier();
        var classifier = Reusing(inner, source, ReuseMode.On, Stored() with { FallbackReason = "classifier_error" });

        await classifier.ClassifyAsync(Request, CancellationToken.None);

        Assert.Equal(1, inner.Calls);
    }

    [Fact]
    public async Task an_unreadable_previous_payload_leaves_the_classification_live()
    {
        var source = NewSource();
        var inner = new CountingRiskClassifier();
        var classifier = ReusingRiskClassifier.For(inner, Query(source, Previous(ReuseMode.On)), 1, _ => throw new JsonException("bad"), NullLogger.Instance);

        await classifier.ClassifyAsync(Request, CancellationToken.None);

        Assert.Equal(1, inner.Calls);
    }

    [Fact]
    public void without_a_previous_result_or_with_another_payload_schema_the_classifier_is_the_configured_one()
    {
        var inner = new CountingRiskClassifier();

        Assert.Same(inner, ReusingRiskClassifier.For(inner, Query("AM", previous: null), 1, _ => throw new InvalidOperationException("not read"), NullLogger.Instance));
        Assert.Same(inner, ReusingRiskClassifier.For(inner, Query("AM", Previous(ReuseMode.On)), 2, _ => throw new InvalidOperationException("not read"), NullLogger.Instance));
    }

    private static string NewSource() => "T" + Guid.NewGuid().ToString("N")[..8];

    private static IRiskClassifier Reusing(IRiskClassifier inner, string source, ReuseMode mode, RiskClassification stored) =>
        ReusingRiskClassifier.For(inner, Query(source, Previous(mode)), 1, _ => [(Key, stored)], NullLogger.Instance);

    private static RiskClassification Stored() => new()
    {
        IsAboutSubject = true,
        Relevance = 0.9m,
        IsAdverse = true,
        Categories = [new RiskCategoryAssessment("CorruptionFraud", Severities.Medium, "7(c)")],
        Involvement = Involvements.Investigated,
        Summary = "stored",
        EvidenceQuote = "Constructora Andina habría pagado un soborno.",
        ClassifierVersion = TaxonomyRiskClassifier.ClassifierVersion,
    };

    private static PreviousResultDescriptor Previous(ReuseMode mode) => new()
    {
        RetrievedAt = PreviousSearch,
        PayloadSchemaVersion = 1,
        Payload = EmptyObject,
        Mode = mode,
    };

    private static SourceQuery Query(string source, PreviousResultDescriptor? previous) => new()
    {
        SearchId = Guid.NewGuid(),
        ResultId = Guid.NewGuid(),
        TenantCode = "t",
        RequestedAt = new DateTimeOffset(Today.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero),
        Subject = new SubjectDescriptor { Id = Guid.NewGuid(), Type = SubjectType.Company, Name = ClassificationRequests.Andina.Name, Country = "PE" },
        Source = new SourceDescriptor { Code = source, TimeoutSeconds = 60, MaxConcurrency = 1, PayloadSchemaVersion = 1, Settings = EmptyObject },
        Settings = SourceSettings.From(EmptyObject),
        RiskTaxonomy = Taxonomy,
        Previous = previous,
    };
}
