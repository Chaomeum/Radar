using System.Security.Cryptography;
using System.Text.Json;
using Radar.Api.Infrastructure.Persistence;
using Radar.Contracts;

namespace Radar.Api.Screening;

/// <summary>Compatibility of the effective search policy, independent of scheduling and request order.</summary>
internal static class ScreeningPolicy
{
    internal static string Key(Guid applicationId, Guid subjectId, ScreeningInput input,
        IEnumerable<Source> candidates, IReadOnlyList<RiskCategoryDescriptor>? taxonomy)
    {
        // Bump when eligibility or matching semantics change outside the catalog.
        var policy = new
        {
            Version = 1,
            applicationId,
            subjectId,
            input.Name,
            input.DocumentType,
            input.Scope,
            Sources = candidates.OrderBy(s => s.Code, StringComparer.Ordinal).Select(s => new
            {
                s.Id, s.Code, s.Country, s.SubjectTypes, s.PayloadSchemaVersion, s.Settings,
                s.ExecutionProfile, s.CacheTtlHours,
                NameOnly = SearchScope.ForeignNameOnly(s, input.Country, input.Scope),
            }),
            taxonomy,
        };
        return Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(policy)));
    }

    internal static bool Matches(string? before, string? current) =>
        !string.IsNullOrEmpty(before) && string.Equals(before, current, StringComparison.Ordinal);
}
