using Radar.Api.Domain.Screening;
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

        var sections = subject.Sources.Select(Section).ToList();
        var all = sections.SelectMany(section => section.Findings).ToList();
        var relevant = all
            .Where(finding => Severities.Rank(finding.Severity) >= 2)
            .OrderByDescending(finding => Severities.Rank(finding.Severity))
            .ThenBy(finding => finding.SourceName, StringComparer.Ordinal)
            .Take(MaxRelevantFindings)
            .ToList();
        var matches = sections.Sum(section => section.MatchCount);

        ReportComparison? comparison = null;
        if (screening.Origin == ScreeningOrigin.Automatic && screening.Status == ScreeningStatus.Completed &&
            previous?.Status == ScreeningStatus.Completed && previous.Subjects.FirstOrDefault() is { } before &&
            sections.Count > 0 && sections.All(section => section.ReviewNote is null) &&
            before.Sources.All(source => source.ReviewCode is null) &&
            before.Sources.Select(source => source.Source).ToHashSet(StringComparer.Ordinal).SetEquals(sections.Select(section => section.Code)))
        {
            var earlier = before.Sources.Select(Section).ToList();
            var earlierKeys = earlier.SelectMany(section => section.Findings).Select(Key).ToHashSet(StringComparer.Ordinal);
            var currentKeys = all.Select(Key).ToHashSet(StringComparer.Ordinal);
            comparison = new ReportComparison(
                previous.RequestedAt,
                before.RiskLevel,
                subject.RiskLevel,
                earlier.Sum(section => section.MatchCount),
                matches,
                [.. all.Where(finding => !earlierKeys.Contains(Key(finding)))],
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
            comparison);
    }

    private static string Key(ReportFinding finding) =>
        $"{finding.SourceName}|{finding.FindingType}|{finding.MatchedName}|{finding.MatchedDocument}|{finding.Description}";

    private static ReportSourceSection Section(SourceResultView source) =>
        new(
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
                    finding.Url))],
            ReportLabels.ReviewNote(source.ReviewCode));
}
