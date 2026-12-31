using System.Text.Json;
using Radar.Api.Domain.Screening;
using Radar.Contracts;

namespace Radar.Api.Screening;

/// <summary>What one source answered for the subject.</summary>
public sealed record SourceResultView(
    string Source,
    string SourceName,
    string Category,
    SearchStatus Status,
    bool FromCache,
    string? ErrorCode,
    string? ErrorMessage,
    ResultView? Result)
{
    public string? ReviewCode
    {
        get
        {
            if (Status != SearchStatus.Completed || Result is not { } result)
            {
                return "MissingResult";
            }

            bool Flag(string key) => result.Payload.ValueKind == JsonValueKind.Object &&
                result.Payload.TryGetProperty(key, out var flag) && flag.ValueKind == JsonValueKind.True;

            if (Source == "OFAC" && Flag("otherTypeNameMatch"))
            {
                return "VerifySubjectType";
            }

            if (result.IsPartial)
            {
                return "PartialResult";
            }

            if (Source == NewsCoverage.SourceCode && NewsCoverage.IsLimited(result.Payload))
            {
                return "ProcessingLimit";
            }

            if (Source == NewsCoverage.SourceCode && Flag("requiresContextReview"))
            {
                return "VerifyNewsContext";
            }

            return ((result.HasMatches || result.MatchCount > 0) && result.Findings.Count == 0) ||
                result.Findings.Any(finding => Severities.Rank(finding.Severity) == 0)
                ? "MissingSeverity"
                : result.Findings.Any(f => IdentityEvidence.NeedsReview(f.IdentityEvidence)) ? "VerifyIdentity" : null;
        }
    }
}
