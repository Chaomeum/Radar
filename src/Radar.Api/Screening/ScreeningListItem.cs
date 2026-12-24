using System.Text.Json;
using Radar.Api.Domain.Screening;
using Radar.Contracts;

namespace Radar.Api.Screening;

/// <summary>A row of <c>GET /api/v1/screenings</c>.</summary>
public sealed record ScreeningListItem(
    Guid Id,
    ScreeningStatus Status,
    string? ExternalReference,
    string? SubjectName,
    SubjectType? SubjectType,
    DateTimeOffset RequestedAt,
    DateTimeOffset? CompletedAt,
    string? RequestedBy = null,
    ScreeningOrigin Origin = ScreeningOrigin.Manual,
    string? SubjectDocumentType = null,
    string? SubjectTaxId = null);
