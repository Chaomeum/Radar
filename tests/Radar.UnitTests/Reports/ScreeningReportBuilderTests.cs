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
    [InlineData("FINRA", "CRD")]
    [InlineData("WBDEBARRED", "no verificó el RUC")]
    [InlineData("OFAC", "ficha de OFAC")]
    public void a_name_match_is_a_candidate_even_at_full_score(string code, string hint)
    {
        var finding = Finding("Sanction", "High", "Example") with
        {
            Score = 100, MatchedDocument = code == "OFAC" ? null : "20123456789",
        };
        var source = Source(code, 1, finding) with { FromCache = true };
        var json = JsonSerializer.SerializeToElement(source, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.Equal("VerifyIdentity", json.GetProperty("reviewCode").GetString());
        var hit = json.GetProperty("result").GetProperty("findings")[0];
        Assert.Equal("NameOnly", hit.GetProperty("identityEvidence").GetString());
        Assert.Equal(JsonValueKind.Null, hit.GetProperty("matchedDocument").ValueKind);
        var model = ScreeningReportBuilder.Build(Screening(ScreeningOrigin.Manual), Results(source), null, Now);
        Assert.True(model.RequiresReview);
        Assert.Equal(1, model.TotalMatches);
        Assert.Equal(RiskLevel.High, model.RiskLevel);
        Assert.Contains(hint, Assert.Single(model.RelevantFindings).IdentityNote);
        Assert.NotEmpty(ScreeningReportRenderer.Render(model));
    }

    [Fact]
    public void identity_is_per_finding_and_preserves_other_review_reasons()
    {
        var name = Finding("Sanction", "Medium", "Name");
        var document = name with { MatchedDocument = "DOC12345" };
        var mixed = Source("OFAC", 2, name, document);
        Assert.Equal("VerifyIdentity", mixed.ReviewCode);
        var partial = mixed with { Result = mixed.Result! with { IsPartial = true } };
        Assert.Equal("PartialResult", partial.ReviewCode);
        var model = ScreeningReportBuilder.Build(Screening(ScreeningOrigin.Manual), Results(partial), null, Now);
        var hits = Assert.Single(model.Sources).Findings;
        Assert.Contains("Solo nombre", hits[0].IdentityNote);
        Assert.Contains("Documento coincidente", hits[1].IdentityNote);
        Assert.Null(Source("OFAC", 1, document).ReviewCode);
        Assert.Null(Source("FINRA", 0).ReviewCode);
        Assert.Null(name.ForSource("AM").IdentityEvidence);
        Assert.Equal("Insufficient", (name with { MatchedName = null }).ForSource("OFAC").IdentityEvidence);
    }

    [Fact]
    public void t21_execution_states_reconcile_with_the_selection_and_preserve_cache_provenance()
    {
        var cached = Source("OFAC", 0) with { FromCache = true };
        static SourceResultView Missing(string code, SearchStatus status, string error) =>
            new(code, code, "Registry", status, false, error, null, null);
        var results = Results(Source("FINRA", 0), cached,
            Missing("SUNAT", SearchStatus.Skipped, SearchErrorCodes.InvalidTaxId),
            Missing("C", SearchStatus.Failed, SearchErrorCodes.Cancelled),
            Missing("D", SearchStatus.Expired, SearchErrorCodes.Expired),
            Missing("E", SearchStatus.Failed, SearchErrorCodes.SourceUnavailable)) with
        {
            SelectedCount = 8, Scope = SearchScope.Custom,
            NotApplicable = [new("SECOP", NotApplicableReasons.CountryMismatch), new("FBI", NotApplicableReasons.SubjectTypeNotSupported)],
        };
        var screening = Screening(ScreeningOrigin.Manual) with
        {
            Scope = results.Scope, SelectedCount = results.SelectedCount, NotApplicable = results.NotApplicable,
            Searches = [.. results.Subjects[0].Sources.Select(s => new SearchView(Guid.NewGuid(), s.Source, s.Status, s.FromCache,
                0, null, s.ErrorCode, null, null, null, "Http", null, Now, null, null, []))],
        };
        var model = ScreeningReportBuilder.Build(screening, results, null, Now);
        Assert.Equal(new ScreeningCoverage(8, 2, 1, 1, 1, 1, 1, 1, 0), model.Coverage);
        Assert.Equal(screening.Coverage, results.Coverage);
        Assert.Equal(results.Coverage, model.Coverage);
        Assert.True(model.Coverage.Reconciled);
        Assert.True(model.RequiresReview);
        Assert.Equal(6, model.Coverage.Planned);
        Assert.Equal(Now, Assert.Single(model.Sources, source => source.FromCache).RetrievedAt);
        Assert.Equal(SearchScope.Custom, model.Scope);
        Assert.Equal(2, model.Exclusions.Count);
        Assert.NotEmpty(ScreeningReportRenderer.Render(model));
    }

    [Fact]
    public void t21_unknown_historical_selection_is_distinct_from_a_mismatched_total()
    {
        var legacy = Screening(ScreeningOrigin.Manual);
        var results = Results(Source("OFAC", 0));
        Assert.Null(ScreeningReportBuilder.Build(legacy, results, null, Now).Coverage.Reconciled);
        var inconsistent = ScreeningReportBuilder.Build(legacy with { SelectedCount = 2, NotApplicable = [] }, results, null, Now);
        Assert.False(inconsistent.Coverage.Reconciled);
        Assert.True(inconsistent.RequiresReview);
        var pending = ScreeningCoverage.Count(2, 0, [(SearchStatus.Pending, false, null), (SearchStatus.Running, false, null)]);
        Assert.Equal(2, pending.InProgress);
        Assert.Equal(0, pending.Fresh);
    }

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
    [InlineData("AM", "requiresContextReview", "VerifyNewsContext")]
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
        static FindingView Document(string severity, string label) =>
            Finding("Sanction", severity, label) with { MatchedDocument = "DOC-" + label };
        var previous = Results(Source("OFAC", 2, Document("High", "Old"), Document("High", "Kept")));
        var current = Results(Source("OFAC", 2, Document("High", "Kept"), Document("Medium", "New")));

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
        Assert.True(model.RequiresReview);
        Assert.Null(model.Comparison);
        Assert.Equal(ReportLabels.ReviewNote(expectedReview ?? "ChangedNewsWindow"), Assert.Single(model.Sources).ReviewNote);
        Assert.NotEmpty(ScreeningReportRenderer.Render(model));
    }

    [Fact]
    public void t16_changing_the_representative_url_does_not_resolve_news_in_either_output()
    {
        var before = Finding("Media", "High", "Same story") with { Url = "https://example.test/first" };
        var after = before with { Url = "https://example.test/second" };
        var model = ScreeningReportBuilder.Build(Screening(ScreeningOrigin.Automatic),
            Results(News(365, after)), Results(News(365, before)), Now);
        Assert.Equal(ReportLabels.ReviewNote("MissingNews"), Assert.Single(model.Sources).ReviewNote);
        Assert.Null(model.Comparison);
        Assert.True(model.RequiresReview);

        static FindingsSnapshot Snapshot(FindingView f)
        {
            var key = FindingFingerprint.Compute("AM", f.FindingType, f.MatchedName, f.MatchedDocument, f.EventDate, f.Url, f.Description);
            return new FindingsSnapshot([new FindingFact("AM", key, f.FindingType, f.MatchedName, f.Severity)],
                new HashSet<string>(StringComparer.Ordinal) { "AM" });
        }

        var diff = FindingsDiff.Compare(Snapshot(before), Snapshot(after));
        Assert.Equal(1, diff.NewCount);
        Assert.Equal(0, diff.ResolvedCount);
    }

    [Theory]
    [InlineData(365, 365, false, false)]
    [InlineData(365, 365, true, true)]
    [InlineData(3650, 365, false, true)]
    [InlineData(365, 3650, false, true)]
    [InlineData(null, 365, false, true)]
    [InlineData(365, null, false, true)]
    [InlineData(null, null, true, true)]
    public void t16_news_comparison_needs_known_equal_windows_and_no_unexplained_loss(
        int? oldDays, int? newDays, bool missing, bool review)
    {
        var known = Finding("Media", "High", "Known");
        var added = Finding("Media", "Medium", "New");
        var previous = Results(News(oldDays, known));
        var current = Results(missing ? News(newDays, added) : News(newDays, known, added));
        var model = ScreeningReportBuilder.Build(Screening(ScreeningOrigin.Automatic), current, previous, Now);
        Assert.Equal(review, model.RequiresReview);
        Assert.Equal(review, model.Comparison is null);
        Assert.Contains(model.RelevantFindings, finding => finding.Description == "New");
        if (!review)
        {
            Assert.Equal("New", Assert.Single(model.Comparison!.NewFindings).Description);
            Assert.Equal(0, model.Comparison.ResolvedFindings);
        }
    }

    [Theory]
    [InlineData("beyondArticleLimit")]
    [InlineData("beyondClassificationLimit")]
    [InlineData("beyondFindingLimit")]
    public void news_limit_counters_are_actionable_even_without_the_aggregate_flag(string counter)
    {
        var source = Source("AM", 0);
        var payload = JsonSerializer.SerializeToElement(new Dictionary<string, int> { [counter] = 1 });
        var limited = source with { Result = source.Result! with { Payload = payload } };
        Assert.Equal("ProcessingLimit", limited.ReviewCode);
    }

    [Fact]
    public void a_title_edit_at_the_same_url_and_date_is_not_a_new_news_finding()
    {
        var old = Finding("Media", "High", "Initial title") with { Url = "https://example.test/1" };
        var edited = old with { Description = "Updated title" };
        var model = ScreeningReportBuilder.Build(Screening(ScreeningOrigin.Automatic),
            Results(News(365, edited)), Results(News(365, old)), Now);
        Assert.NotNull(model.Comparison);
        Assert.Empty(model.Comparison.NewFindings);
        Assert.Equal(0, model.Comparison.ResolvedFindings);
    }

    private static SourceResultView News(int? days, params FindingView[] items)
    {
        var source = Source("AM", items.Length, items);
        var payload = JsonSerializer.SerializeToElement(new { settings = new { lookbackDays = days } });
        return source with { Result = source.Result! with { Payload = payload } };
    }

    private static ScreeningResponse Screening(ScreeningOrigin origin) =>
        new(Guid.NewGuid(), ScreeningStatus.Completed, "supplier:1", "tenant", "app", Now.AddMinutes(-5), Now, new SubjectView(Guid.NewGuid(), SubjectType.Company, "ACME SAC", "PE", "20123456789", "RUC"),
            [], new ScreeningLinks("/a", "/b"), "ana@example.com", origin);

    private static ScreeningResultsResponse Results(params SourceResultView[] sources)
    {
        var severities = sources.SelectMany(source => source.Result?.Findings ?? []).Select(finding => finding.Severity);
        return new ScreeningResultsResponse(Guid.NewGuid(), ScreeningStatus.Completed, "supplier:1", Now.AddMinutes(-5), Now,
            [new SubjectResultsView(Guid.NewGuid(), "Main", SubjectType.Company, "ACME SAC", "PE", "20123456789", RiskLevels.From(severities), sources, "RUC")]) { PolicyKey = "same" };
    }

    private static SourceResultView Source(string code, int matches, params FindingView[] findings) =>
        new(code, code, "Sanctions", SearchStatus.Completed, false, null, null,
            new ResultView(Guid.NewGuid(), matches > 0, matches, null, Now, Now.AddDays(1), 1, JsonDocument.Parse("{}").RootElement.Clone(), [.. findings.Select(f => f.ForSource(code))], [], false));

    private static FindingView Finding(string type, string severity, string description) =>
        new(Guid.NewGuid(), type, null, severity, null, null, null, null, "ACME", null, null, description, null, null, null);

    [Theory]
    [InlineData(null, false)]
    [InlineData("different", false)]
    [InlineData("same", true)]
    public void monitoring_omits_comparison_for_unknown_or_changed_policy_or_current_cache(string? key, bool cached)
    {
        var previous = Results(Source("OFAC", 1, Finding("Sanction", "High", "ACME"))) with { PolicyKey = key };
        var current = Results(Source("OFAC", 0) with { FromCache = cached });
        var model = ScreeningReportBuilder.Build(Screening(ScreeningOrigin.Automatic), current, previous, Now);
        Assert.True(model.IncompatibleComparison);
        Assert.Null(model.Comparison);
        Assert.NotEmpty(ScreeningReportRenderer.Render(model));
    }
}
