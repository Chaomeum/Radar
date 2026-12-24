using System.Text.Json;
using Radar.Api.Domain.Screening;
using Radar.Contracts;

namespace Radar.Api.Screening;

/// <summary>Results of one subject.</summary>
public sealed record SubjectResultsView(
    Guid SubjectId,
    string Role,
    SubjectType Type,
    string Name,
    string? Country,
    string? TaxId,
    RiskLevel RiskLevel,
    IReadOnlyList<SourceResultView> Sources,
    string? DocumentType = null);
