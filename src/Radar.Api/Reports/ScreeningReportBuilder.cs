using Radar.Api.Domain.Screening;
using Radar.Api.Monitoring;
using Radar.Api.Screening;
using Radar.Contracts;

namespace Radar.Api.Reports;

/// <summary>Builds the <see cref="ScreeningReportModel"/> from a screening and its results; pure, so it is unit-tested without a database.</summary>
public static class ScreeningReportBuilder
{
    /// <summary>How many findings the executive page lists.</summary>
    public const int MaxRelevantFindings = 10;

    /// <summary>Builds the model for the first subject of the screening; <paramref name="previous"/> (the earlier completed search of the same third party) adds the changes versus it.</summary>
    public static ScreeningReportModel Build(ScreeningResponse screening, ScreeningResultsResponse results, ScreeningResultsResponse? previous, DateTimeOffset generatedAt)
    {
        ArgumentNullException.ThrowIfNull(screening);
        ArgumentNullException.ThrowIfNull(results);
        var subject = results.Subjects.FirstOrDefault() ?? throw new InvalidOperationException($"The screening {screening.Id} has no subject.");

        var incompatible = screening.Origin == ScreeningOrigin.Automatic && previous is not null &&
            (!ScreeningPolicy.Matches(previous.PolicyKey, results.PolicyKey) ||
                subject.Sources.Any(s => s.FromCache) || previous.Subjects.Any(prior => prior.Sources.Any(s => s.FromCache)));
        var priorNews = !incompatible && screening.Origin == ScreeningOrigin.Automatic
            ? previous?.Subjects.FirstOrDefault()?.Sources.FirstOrDefault(s => s.Source == NewsCoverage.SourceCode)?.Result
            : null;
        var sections = subject.Sources.Select(source => Section(source, priorNews)).ToList();

        var coverage = ScreeningCoverage.Count(screening.SelectedCount, screening.NotApplicable?.Count,
            subject.Sources.Select(s => (s.Status, s.FromCache, s.ErrorCode)));
        var all = sections.SelectMany(section => section.Findings).ToList();
        var relevant = all
            .Where(finding => Severities.Rank(finding.Severity) >= 2)
            .OrderByDescending(finding => Severities.Rank(finding.Severity))
            .ThenBy(finding => finding.SourceName, StringComparer.Ordinal)
            .Take(MaxRelevantFindings)
            .ToList();
        var matches = sections.Sum(section => section.MatchCount);

        ReportComparison? comparison = null;
        if (!incompatible && screening.Origin == ScreeningOrigin.Automatic && screening.Status == ScreeningStatus.Completed &&
            previous?.Status == ScreeningStatus.Completed && previous.Subjects.FirstOrDefault() is { } before &&
            coverage.Reconciled != false && previous.Coverage.Reconciled != false &&
            sections.Count > 0 && sections.All(section => section.ReviewNote is null) &&
            before.Sources.All(source => source.ReviewCode is null) &&
            before.Sources.Select(source => source.Source).ToHashSet(StringComparer.Ordinal).SetEquals(sections.Select(section => section.Code)))
        {
            var earlier = before.Sources.Select(source => Section(source, null)).ToList();
            var earlierKeys = Keyed(earlier).Select(item => item.Key).ToHashSet();
            var current = Keyed(sections).ToList();
            var currentKeys = current.Select(item => item.Key).ToHashSet();
            comparison = new ReportComparison(
                previous.RequestedAt,
                before.RiskLevel,
                subject.RiskLevel,
                earlier.Sum(section => section.MatchCount),
                matches,
                [.. current.Where(item => !earlierKeys.Contains(item.Key)).Select(item => item.Finding)],
                earlierKeys.Count(key => !currentKeys.Contains(key)));
        }

        return new ScreeningReportModel(
            screening.Id,
            subject.Name,
            subject.Type,
            subject.Country,
            subject.DocumentType,
            subject.TaxId,
            screening.RequestedBy,
            screening.RequestedAt,
            screening.CompletedAt,
            screening.Origin,
            screening.Status,
            subject.RiskLevel,
            matches,
            generatedAt,
            sections,
            relevant,
            comparison,
            screening.Scope,
            coverage,
            screening.NotApplicable ?? [])
        {
            IncompatibleComparison = incompatible,
        };
    }

    private static string? NewsReview(ResultView previous, ResultView current)
    {
        if (NewsCoverage.LookbackDays(previous.Payload) is not { } before ||
            NewsCoverage.LookbackDays(current.Payload) is not { } after)
        {
            return "UnknownNewsWindow";
        }

        if (before != after)
        {
            return "ChangedNewsWindow";
        }

        static string Key(FindingView f) => FindingFingerprint.Compute(NewsCoverage.SourceCode, f.FindingType,
            f.MatchedName, f.MatchedDocument, f.EventDate, f.Url, f.Description);

        return previous.Findings.Select(Key).Except(current.Findings.Select(Key), StringComparer.Ordinal).Any()
            ? "MissingNews"
            : null;
    }

    private static IEnumerable<(string Key, ReportFinding Finding)> Keyed(IEnumerable<ReportSourceSection> sections) =>
        sections.SelectMany(section => section.Findings.Select(f => (Key(section.Code, f), f)));

    private static string Key(string code, ReportFinding finding) =>
        code == NewsCoverage.SourceCode
            ? FindingFingerprint.Compute(code, finding.FindingType, finding.MatchedName, finding.MatchedDocument,
                finding.EventDate, finding.Url, finding.Description)
            : $"{finding.SourceName}|{finding.FindingType}|{finding.MatchedName}|{finding.MatchedDocument}|{finding.Description}";

    private static ReportSourceSection Section(SourceResultView source, ResultView? priorNews)
    {
        var review = source.ReviewCode;
        if (review is null && source.Source == NewsCoverage.SourceCode && priorNews is not null && source.Result is { } current)
        {
            review = NewsReview(priorNews, current);
        }

        return new ReportSourceSection(
            source.Source,
            source.SourceName,
            source.Category,
            source.Status,
            source.Result?.MatchCount ?? 0,
            source.ErrorMessage,
            [.. (source.Result?.Findings ?? [])
                .OrderByDescending(finding => Severities.Rank(finding.Severity))
                .Select(finding => new ReportFinding(
                    source.SourceName,
                    finding.FindingType,
                    finding.Severity,
                    finding.Description,
                    finding.MatchedName,
                    finding.MatchedDocument,
                    finding.EventDate,
                    finding.Url,
                    finding.IdentityEvidence switch
                    {
                        IdentityEvidence.DocumentMatch => "Documento coincidente en la fuente.",
                        IdentityEvidence.NameOnly when source.Source == "WBDEBARRED" => "Solo nombre. El Banco Mundial no verificó el RUC.",
                        IdentityEvidence.NameOnly when source.Source == "FINRA" => "Solo nombre. Verifica el número CRD en BrokerCheck.",
                        IdentityEvidence.NameOnly => "Solo nombre. Verifica la identidad en la ficha de OFAC.",
                        IdentityEvidence.Insufficient => "Faltan datos para verificar la identidad.",
                        _ => null,
                    }))],
            ReportLabels.ReviewNote(review),
            source.FromCache,
            source.Result?.RetrievedAt,
            source.ErrorCode);
    }
}
