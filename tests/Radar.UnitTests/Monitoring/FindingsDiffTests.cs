using Radar.Api.Domain.Monitoring;
using Radar.Api.Monitoring;

namespace Radar.UnitTests.Monitoring;

public sealed class FindingsDiffTests
{
    private static readonly IReadOnlySet<string> Ofac = new HashSet<string> { "OFAC" };

    private static FindingFact Fact(string key, string severity, string source = "OFAC") => new(source, key, "Sanction", "ACME", severity);

    private static FindingsSnapshot Snapshot(IReadOnlySet<string>? answered = null, params FindingFact[] findings) => new(findings, answered ?? Ofac);

    [Fact]
    public void missing_name_only_candidates_never_count_as_resolved_or_hide_other_changes()
    {
        var candidate = Fact("candidate", "High") with { IdentityPending = true };
        var missing = FindingsDiff.ForMonitoring(Snapshot(null, candidate), Snapshot(), "A", "A");
        Assert.True(missing.MissingUnverifiedCandidate);
        Assert.Equal(SupplierChangeKind.Baseline, missing.Kind);
        Assert.Equal(0, missing.ResolvedCount);
        var mixed = FindingsDiff.ForMonitoring(Snapshot(null, candidate, Fact("other", "Low")),
            Snapshot(null, Fact("new", "Medium")), "A", "A");
        Assert.Equal(SupplierChangeKind.Changed, mixed.Kind);
        Assert.True(mixed.MissingUnverifiedCandidate);
        Assert.Equal(1, mixed.NewCount);
        Assert.Equal(1, mixed.ResolvedCount);
        Assert.DoesNotContain(mixed.Changes, change => change.Severity == "High");
    }

    [Fact]
    public void a_partial_source_keeps_new_and_worsening_findings_without_resolving_missing_ones()
    {
        var before = Snapshot(null, Fact("missing", "High"), Fact("kept", "Low"));
        var after = Snapshot(null, Fact("kept", "High"), Fact("new", "Medium")) with { PartialSources = Ofac };
        var diff = FindingsDiff.Compare(before, after);

        Assert.Equal(0, diff.ResolvedCount);
        Assert.Equal(1, diff.NewCount);
        Assert.Equal(1, diff.SeverityIncreasedCount);
    }

    [Fact]
    public void no_findings_before_and_after_is_unchanged()
    {
        var result = FindingsDiff.Compare(Snapshot(), Snapshot());

        Assert.Equal(SupplierChangeKind.Unchanged, result.Kind);
        Assert.Empty(result.Changes);
    }

    [Fact]
    public void findings_where_there_were_none_are_new_findings()
    {
        var result = FindingsDiff.Compare(Snapshot(), Snapshot(null, Fact("a", "High")));

        Assert.Equal(SupplierChangeKind.NewFindings, result.Kind);
        Assert.Equal(1, result.NewCount);
        Assert.Equal(FindingChangeKind.New, Assert.Single(result.Changes).Change);
    }

    [Fact]
    public void the_same_findings_are_unchanged_even_when_the_order_or_the_repetitions_differ()
    {
        var before = Snapshot(null, Fact("a", "High"), Fact("b", "Low"));
        var after = Snapshot(null, Fact("b", "Low"), Fact("a", "High"), Fact("a", "High"));

        Assert.Equal(SupplierChangeKind.Unchanged, FindingsDiff.Compare(before, after).Kind);
    }

    [Fact]
    public void a_finding_that_appears_next_to_existing_ones_is_a_change()
    {
        var result = FindingsDiff.Compare(Snapshot(null, Fact("a", "Low")), Snapshot(null, Fact("a", "Low"), Fact("b", "Medium")));

        Assert.Equal(SupplierChangeKind.Changed, result.Kind);
        Assert.Equal(1, result.NewCount);
        Assert.Equal(0, result.ResolvedCount);
    }

    [Fact]
    public void missing_news_does_not_hide_new_or_worse_news_or_a_resolution_in_another_source()
    {
        var answered = new HashSet<string> { "AM", "OFAC" };
        var previous = Snapshot(answered, Fact("missing", "High", "AM"), Fact("raised", "Low", "AM"), Fact("removed", "High"));
        var current = Snapshot(answered, Fact("new", "Medium", "AM"), Fact("raised", "High", "AM"));
        var diff = FindingsDiff.Compare(previous, current);

        Assert.Equal(1, diff.NewCount);
        Assert.Equal(1, diff.SeverityIncreasedCount);
        Assert.Equal(1, diff.ResolvedCount);
        Assert.Equal("OFAC", Assert.Single(diff.Changes, change => change.Change == FindingChangeKind.Resolved).Source);
    }

    [Fact]
    public void a_finding_that_disappears_is_resolved()
    {
        var result = FindingsDiff.Compare(Snapshot(null, Fact("a", "High")), Snapshot());

        Assert.Equal(SupplierChangeKind.Changed, result.Kind);
        Assert.Equal(1, result.ResolvedCount);
        Assert.Equal(FindingChangeKind.Resolved, Assert.Single(result.Changes).Change);
    }

    [Fact]
    public void a_higher_severity_is_reported_and_a_lower_one_is_not()
    {
        var up = FindingsDiff.Compare(Snapshot(null, Fact("a", "Low")), Snapshot(null, Fact("a", "High")));
        var down = FindingsDiff.Compare(Snapshot(null, Fact("a", "High")), Snapshot(null, Fact("a", "Low")));

        Assert.Equal(SupplierChangeKind.Changed, up.Kind);
        var change = Assert.Single(up.Changes);
        Assert.Equal(FindingChangeKind.SeverityIncreased, change.Change);
        Assert.Equal("Low", change.PreviousSeverity);
        Assert.Equal(SupplierChangeKind.Unchanged, down.Kind);
    }

    [Fact]
    public void a_source_that_did_not_answer_now_does_not_resolve_its_findings()
    {
        var before = new FindingsSnapshot([Fact("a", "High"), Fact("x", "Low", "UN")], new HashSet<string> { "OFAC", "UN" });
        var after = new FindingsSnapshot([Fact("a", "High")], new HashSet<string> { "OFAC" });

        var result = FindingsDiff.Compare(before, after);

        Assert.Equal(SupplierChangeKind.Unchanged, result.Kind);
    }

    [Fact]
    public void the_fingerprint_ignores_case_and_spaces_but_not_the_content()
    {
        var one = FindingFingerprint.Compute("OFAC", "Sanction", " Acme  SAC ", "123", new DateOnly(2026, 1, 1), null, "Listed");
        var same = FindingFingerprint.Compute("ofac", "sanction", "ACME SAC", "123", new DateOnly(2026, 1, 1), null, "listed");
        var other = FindingFingerprint.Compute("OFAC", "Sanction", "ACME SAC", "123", new DateOnly(2026, 1, 2), null, "Listed");
        var byUrl = FindingFingerprint.Compute("OFAC", "Sanction", "ACME SAC", "123", new DateOnly(2026, 1, 1), "https://x/1", "different text");

        Assert.Equal(one, same);
        Assert.NotEqual(one, other);
        Assert.NotEqual(one, byUrl);
        Assert.Equal(16, one.Length);
    }

    [Theory]
    [InlineData("A", "B")]
    [InlineData(null, null)]
    [InlineData(null, "B")]
    public void incompatible_policies_keep_new_and_worse_signals_but_never_resolve(string? previous, string? current)
    {
        var before = Snapshot(null, Fact("missing", "High"), Fact("kept", "Low"));
        var after = Snapshot(null, Fact("kept", "High"), Fact("new", "Medium"));
        var diff = FindingsDiff.ForMonitoring(before, after, previous, current);
        Assert.True(diff.IncompatibleCoverage);
        Assert.Equal(0, diff.ResolvedCount);
        Assert.Equal(1, diff.NewCount);
        Assert.Equal(1, diff.SeverityIncreasedCount);
        Assert.Equal(SupplierChangeKind.Changed, diff.Kind);
    }

    [Fact]
    public void losing_a_source_establishes_a_new_baseline_even_when_another_source_answered()
    {
        var before = Snapshot(new HashSet<string> { "OFAC", "FINRA" }, Fact("missing", "High"));
        var diff = FindingsDiff.ForMonitoring(before, Snapshot(), "A", "A");
        Assert.True(diff.IncompatibleCoverage);
        Assert.Equal(SupplierChangeKind.Baseline, diff.Kind);
        Assert.Equal(0, diff.ResolvedCount);
        var partial = Snapshot(before.AnsweredSources) with { PartialSources = Ofac };
        Assert.True(FindingsDiff.ForMonitoring(before, partial, "A", "A").IncompatibleCoverage);
        Assert.True(FindingsDiff.ForMonitoring(partial, before, "A", "A").IncompatibleCoverage);
        var complete = FindingsDiff.ForMonitoring(before, Snapshot(before.AnsweredSources), "A", "A");
        Assert.False(complete.IncompatibleCoverage);
        Assert.Equal(1, complete.ResolvedCount);
    }
}
