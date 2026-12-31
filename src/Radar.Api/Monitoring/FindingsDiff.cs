using Radar.Api.Domain.Monitoring;
using Radar.Api.Domain.Screening;
using Radar.Api.Screening;
using Radar.Contracts;

namespace Radar.Api.Monitoring;

/// <summary>Compares the findings of two screenings of the same supplier.</summary>
public static class FindingsDiff
{
    internal static FindingsDiffResult ForMonitoring(FindingsSnapshot previous, FindingsSnapshot current,
        string? previousPolicy, string? currentPolicy)
    {
        var comparable = ScreeningPolicy.Matches(previousPolicy, currentPolicy) &&
            previous.AnsweredSources.SetEquals(current.AnsweredSources) &&
            previous.PartialSources is not { Count: > 0 } && current.PartialSources is not { Count: > 0 };
        var diff = Compare(previous, current, comparable);
        if (comparable)
        {
            return diff;
        }

        // Keep positive signals even when there is no reliable baseline for removal.
        return diff with
        {
            Kind = diff.Kind == SupplierChangeKind.Unchanged ? SupplierChangeKind.Baseline : diff.Kind,
            IncompatibleCoverage = true,
        };
    }

    /// <summary>
    /// Only complete, non-news responses can resolve a missing finding. A source that failed
    /// this time does not make every finding disappear. When the previous screening had no findings (of the sources that answered now)
    /// and the new one has some, the supplier has <see cref="SupplierChangeKind.NewFindings"/>.
    /// </summary>
    /// <param name="previous">The previous screening.</param>
    /// <param name="current">The screening of the run.</param>
    /// <returns>The classification and the changed findings.</returns>
    public static FindingsDiffResult Compare(FindingsSnapshot previous, FindingsSnapshot current) =>
        Compare(previous, current, true);

    private static FindingsDiffResult Compare(FindingsSnapshot previous, FindingsSnapshot current, bool allowResolution)
    {
        ArgumentNullException.ThrowIfNull(previous);
        ArgumentNullException.ThrowIfNull(current);
        var before = Distinct(previous.Findings.Where(finding => current.AnsweredSources.Contains(finding.Source)));
        var now = Distinct(current.Findings);

        var added = now.Where(pair => !before.ContainsKey(pair.Key)).Select(pair => pair.Value).ToList();
        var missing = before
            .Where(pair => allowResolution && pair.Value.Source != NewsCoverage.SourceCode &&
                !now.ContainsKey(pair.Key) && current.PartialSources?.Contains(pair.Value.Source) != true)
            .Select(pair => pair.Value)
            .ToList();
        var removed = missing.Where(f => !f.IdentityPending).ToList();
        var missingCandidate = missing.Any(f => f.IdentityPending);
        var worse = now
            .Where(pair => before.TryGetValue(pair.Key, out var old) && Severities.Rank(pair.Value.Severity) > Severities.Rank(old.Severity))
            .Select(pair => (Now: pair.Value, Before: before[pair.Key]))
            .ToList();

        var changes = new List<FindingChange>();
        changes.AddRange(added.Select(finding => new FindingChange(FindingChangeKind.New, finding.Source, finding.Type, finding.Name, finding.Severity, null)));
        changes.AddRange(worse.Select(pair => new FindingChange(FindingChangeKind.SeverityIncreased, pair.Now.Source, pair.Now.Type, pair.Now.Name, pair.Now.Severity, pair.Before.Severity)));
        changes.AddRange(removed.Select(finding => new FindingChange(FindingChangeKind.Resolved, finding.Source, finding.Type, finding.Name, finding.Severity, null)));

        var kind = changes.Count == 0
            ? (missingCandidate ? SupplierChangeKind.Baseline : SupplierChangeKind.Unchanged)
            : before.Count == 0 ? SupplierChangeKind.NewFindings : SupplierChangeKind.Changed;
        return new FindingsDiffResult(kind, changes, added.Count, removed.Count, worse.Count)
        {
            MissingUnverifiedCandidate = missingCandidate,
        };
    }

    /// <summary>One finding per fingerprint, keeping the most severe when a source repeats it.</summary>
    private static Dictionary<string, FindingFact> Distinct(IEnumerable<FindingFact> findings) =>
        findings
            .GroupBy(finding => finding.Fingerprint, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.OrderByDescending(finding => Severities.Rank(finding.Severity)).First(), StringComparer.Ordinal);
}
