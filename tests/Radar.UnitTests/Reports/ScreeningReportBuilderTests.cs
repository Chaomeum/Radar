using System.Text.Json;
using Radar.Api.Domain.Screening;
using Radar.Api.Monitoring;
using Radar.Api.Reports;
using Radar.Api.Screening;
using Radar.Contracts;

namespace Radar.UnitTests.Reports;

public sealed class ScreeningReportBuilderTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 8, 15, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(SearchStatus.Skipped)]
    [InlineData(SearchStatus.Expired)]
    [InlineData(SearchStatus.Failed)]
    [InlineData(SearchStatus.Completed)]
    public void missing_results_cannot_resolve_earlier_findings(SearchStatus status)
    {
        var missing = Source("AM", 0) with { Status = status, Result = null };
        var previous = Results(Source("AM", 1, Finding("Media", "High", "Previous")));
        var model = ScreeningReportBuilder.Build(Screening(ScreeningOrigin.Automatic), Results(missing), previous, Now);

        Assert.True(model.RequiresReview);
        Assert.Null(model.Comparison);
        Assert.Equal("MissingResult", missing.ReviewCode);
    }

    [Theory]
    [InlineData("OFAC", "otherTypeNameMatch", "VerifySubjectType")]
    [InlineData("AM", "limitReached", "ProcessingLimit")]
    public void a_warning_changes_neither_risk_nor_count(string code, string flag, string expected)
    {
        var source = Source(code, 0);
        var payload = JsonSerializer.SerializeToElement(new Dictionary<string, bool> { [flag] = true });
        var warned = source with { Result = source.Result! with { Payload = payload } };
        var model = ScreeningReportBuilder.Build(Screening(ScreeningOrigin.Manual), Results(warned), null, Now);

        Assert.Equal(expected, warned.ReviewCode);
        Assert.True(model.RequiresReview);
        Assert.Equal(RiskLevel.None, model.RiskLevel);
        Assert.Equal(0, model.TotalMatches);
        Assert.NotEmpty(ScreeningReportRenderer.Render(model));
    }

    [Fact]
    public void partial_coverage_preserves_high_risk_and_prevents_comparison_in_either_direction()
    {
        var source = Source("AM", 1, Finding("Media", "High", "Current"));
        var partial = Results(source with { Result = source.Result! with { IsPartial = true } });
        var automatic = Screening(ScreeningOrigin.Automatic);
        var model = ScreeningReportBuilder.Build(automatic, partial, Results(source), Now);

        Assert.True(model.RequiresReview);
        Assert.Equal(RiskLevel.High, model.RiskLevel);
        Assert.Null(model.Comparison);
        Assert.Null(ScreeningReportBuilder.Build(automatic, Results(source), partial, Now).Comparison);
        Assert.False(ScreeningReportBuilder.Build(automatic, Results(Source("AM", 0)), null, Now).RequiresReview);
        Assert.True(ScreeningReportBuilder.Build(automatic, Results(), null, Now).RequiresReview);
        Assert.True(ScreeningReportBuilder.Build(automatic, Results(Source("AM", 1)), null, Now).RequiresReview);
    }

    [Fact]
    public void the_model_totals_the_matches_and_lists_only_medium_and_high_findings_as_relevant()
    {
        var results = Results(
            Source("OFAC", 2, Finding("Sanction", "High", "Listed"), Finding("Media", "Low", "Mention")),
            Source("ONU", 1, Finding("Sanction", "Medium", "Other")));

        var model = ScreeningReportBuilder.Build(Screening(ScreeningOrigin.Manual), results, null, Now);

        Assert.Equal(3, model.TotalMatches);
        Assert.Equal(RiskLevel.High, model.RiskLevel);
        Assert.Equal(["High", "Medium"], model.RelevantFindings.Select(finding => finding.Severity));
        Assert.Equal(2, model.Sources.Count);
        Assert.Null(model.Comparison);
    }

    [Fact]
    public void a_manual_search_never_carries_a_comparison_even_with_a_previous_one()
    {
        var results = Results(Source("OFAC", 1, Finding("Sanction", "High", "Listed")));

        var model = ScreeningReportBuilder.Build(Screening(ScreeningOrigin.Manual), results, Results(Source("OFAC", 0)), Now);

        Assert.Null(model.Comparison);
    }

    [Fact]
    public void an_automatic_search_reports_new_and_resolved_findings_against_the_previous_one()
    {
        var previous = Results(Source("OFAC", 2, Finding("Sanction", "High", "Old"), Finding("Sanction", "High", "Kept")));
        var current = Results(Source("OFAC", 2, Finding("Sanction", "High", "Kept"), Finding("Sanction", "Medium", "New")));

        var model = ScreeningReportBuilder.Build(Screening(ScreeningOrigin.Automatic), current, previous, Now);

        Assert.NotNull(model.Comparison);
        Assert.Equal(["New"], model.Comparison.NewFindings.Select(finding => finding.Description));
        Assert.Equal(1, model.Comparison.ResolvedFindings);
        Assert.Equal(2, model.Comparison.PreviousMatches);
    }

    [Fact]
    public void a_source_without_result_appears_with_zero_matches_and_its_error()
    {
        var failed = new SourceResultView("SUNAT", "SUNAT", "Registry", SearchStatus.Failed, false, "TIMEOUT", "Timed out", null);

        var model = ScreeningReportBuilder.Build(Screening(ScreeningOrigin.Manual), Results(failed), null, Now);

        var section = Assert.Single(model.Sources);
        Assert.Equal(0, section.MatchCount);
        Assert.Equal("Timed out", section.ErrorMessage);
    }

    [Fact]
    public void the_rendered_report_is_a_pdf_with_several_pages_for_many_findings()
    {
        var findings = Enumerable.Range(0, 60).Select(index => Finding("Sanction", "High", $"Finding number {index} with a long description that has to wrap in the table cell of the report, áéíóú ñ")).ToArray();
        var model = ScreeningReportBuilder.Build(Screening(ScreeningOrigin.Manual), Results(Source("OFAC", 60, findings)), null, Now);

        var pdf = ScreeningReportRenderer.Render(model);

        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(pdf, 0, 4));
        Assert.True(pdf.Length > 5_000);
    }

    [Theory]
    [InlineData("INDECOPI", false, false, "MissingResult")]
    [InlineData("AM", false, false, null)]
    [InlineData("AM", true, false, "ProcessingLimit")]
    [InlineData("AM", false, true, "PartialResult")]
    public void t16_review_flags_and_window_changes_in_the_serialized_view_and_report(
        string code, bool limited, bool partial, string? expectedReview)
    {
        var previous = Source(code, 1, Finding("Media", "High", "Earlier"));
        previous = previous with
        {
            Result = previous.Result! with { Payload = JsonSerializer.SerializeToElement(new { settings = new { lookbackDays = 3650 } }) },
        };
        var source = Source(code, 0);
        var current = code == "INDECOPI"
            ? source with { Status = SearchStatus.Failed, Result = null, ErrorCode = "SourceUnavailable" }
            : source with
            {
                Result = source.Result! with
                {
                    IsPartial = partial,
                    Payload = JsonSerializer.SerializeToElement(new { limitReached = limited, settings = new { lookbackDays = 365 } }),
                },
            };

        var json = JsonSerializer.SerializeToElement(current, JsonSerializerOptions.Web);
        Assert.Equal(expectedReview, json.GetProperty("reviewCode").GetString());
        var model = ScreeningReportBuilder.Build(Screening(ScreeningOrigin.Automatic), Results(current), Results(previous), Now);
        Assert.Equal(expectedReview is not null, model.RequiresReview);
        if (expectedReview is null)
        {
            // T06: the report currently treats the shorter window as comparable.
            Assert.Equal(1, model.Comparison!.ResolvedFindings);
        }
        else
        {
            Assert.Null(model.Comparison);
        }

        Assert.NotEmpty(ScreeningReportRenderer.Render(model));
    }

    [Fact]
    public void t16_changing_only_the_representative_url_currently_changes_monitoring_but_not_the_report()
    {
        var before = Finding("Media", "High", "Same story") with { Url = "https://example.test/first" };
        var after = before with { Url = "https://example.test/second" };
        var model = ScreeningReportBuilder.Build(Screening(ScreeningOrigin.Automatic),
            Results(Source("AM", 1, after)), Results(Source("AM", 1, before)), Now);
        Assert.NotNull(model.Comparison);
        Assert.Empty(model.Comparison.NewFindings);
        Assert.Equal(0, model.Comparison.ResolvedFindings);

        static FindingsSnapshot Snapshot(FindingView f)
        {
            var key = FindingFingerprint.Compute("AM", f.FindingType, f.MatchedName, f.MatchedDocument, f.EventDate, f.Url, f.Description);
            return new FindingsSnapshot([new FindingFact("AM", key, f.FindingType, f.MatchedName, f.Severity)],
                new HashSet<string>(StringComparer.Ordinal) { "AM" });
        }

        var diff = FindingsDiff.Compare(Snapshot(before), Snapshot(after));
        Assert.Equal(1, diff.NewCount);
        Assert.Equal(1, diff.ResolvedCount);
    }

    private static ScreeningResponse Screening(ScreeningOrigin origin) =>
        new(Guid.NewGuid(), ScreeningStatus.Completed, "supplier:1", "tenant", "app", Now.AddMinutes(-5), Now, new SubjectView(Guid.NewGuid(), SubjectType.Company, "ACME SAC", "PE", "20123456789", "RUC"),
            [], new ScreeningLinks("/a", "/b"), "ana@example.com", origin);

    private static ScreeningResultsResponse Results(params SourceResultView[] sources)
    {
        var severities = sources.SelectMany(source => source.Result?.Findings ?? []).Select(finding => finding.Severity);
        return new ScreeningResultsResponse(Guid.NewGuid(), ScreeningStatus.Completed, "supplier:1", Now.AddMinutes(-5), Now,
            [new SubjectResultsView(Guid.NewGuid(), "Main", SubjectType.Company, "ACME SAC", "PE", "20123456789", RiskLevels.From(severities), sources, "RUC")]);
    }

    private static SourceResultView Source(string code, int matches, params FindingView[] findings) =>
        new(code, code, "Sanctions", SearchStatus.Completed, false, null, null,
            new ResultView(Guid.NewGuid(), matches > 0, matches, null, Now, Now.AddDays(1), 1, JsonDocument.Parse("{}").RootElement.Clone(), findings, [], false));

    private static FindingView Finding(string type, string severity, string description) =>
        new(Guid.NewGuid(), type, null, severity, null, null, null, null, "ACME", null, null, description, null, null, null);
}
