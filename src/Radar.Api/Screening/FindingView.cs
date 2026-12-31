using System.Text.Json;
using Radar.Api.Domain.Screening;
using Radar.Contracts;

namespace Radar.Api.Screening;

/// <summary>A normalized finding.</summary>
public sealed record FindingView(
    Guid Id,
    string FindingType,
    string? RiskCategory,
    string? Severity,
    string? Criterion,
    string? Involvement,
    string? ClassifierVersion,
    decimal? Relevance,
    string? MatchedName,
    string? MatchedDocument,
    decimal? Score,
    string Description,
    DateOnly? EventDate,
    decimal? Amount,
    string? Url)
{
    public string? IdentityEvidence { get; init; }

    internal FindingView ForSource(string code) =>
        this with
        {
            IdentityEvidence = Domain.Screening.IdentityEvidence.For(code, MatchedName, MatchedDocument),
            MatchedDocument = code is "FINRA" or "WBDEBARRED" ? null : MatchedDocument,
        };
}
