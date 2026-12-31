namespace Radar.Api.Reports;

/// <summary>One finding as the report shows it.</summary>
public sealed record ReportFinding(
    string SourceName,
    string FindingType,
    string? Severity,
    string Description,
    string? MatchedName,
    string? MatchedDocument,
    DateOnly? EventDate,
    string? Url,
    string? IdentityNote = null);
