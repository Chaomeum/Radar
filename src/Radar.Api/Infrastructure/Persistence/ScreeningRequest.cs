using Radar.Api.Domain.Screening;
using Radar.Contracts;

namespace Radar.Api.Infrastructure.Persistence;

/// <summary>A screening requested by an application for a tenant.</summary>
public sealed class ScreeningRequest
{
    public Guid Id { get; set; }

    public Guid TenantId { get; set; }

    public Guid ApplicationId { get; set; }

    public string? ExternalReference { get; set; }

    public string? IdempotencyKey { get; set; }

    /// <summary>SHA-256 (hex) of the normalized request, to tell a replay from a different request with the same key.</summary>
    public required string RequestHash { get; set; }

    public ScreeningStatus Status { get; set; }

    public DateTimeOffset RequestedAt { get; set; }

    /// <summary>Who asked for it: the email of the portal user, or the code of the application when it came through the API; null for the ones created before this was recorded.</summary>
    public string? RequestedBy { get; set; }

    /// <summary>Whether a person asked for it or Radar did on a schedule.</summary>
    public ScreeningOrigin Origin { get; set; }

    /// <summary>How many sources the tenant had chosen when it was created; null for the ones created before this was recorded.</summary>
    public int? SelectedCount { get; set; }

    public string? SearchScope { get; set; }

    public string? PolicyKey { get; set; }

    /// <summary>JSON list of the chosen sources that did not apply to the subject (see <see cref="Radar.Api.Screening.NotApplicableSource"/>); null when not recorded.</summary>
    public string? NotApplicableJson { get; set; }

    public DateTimeOffset? CompletedAt { get; set; }

    public List<ScreeningSubject> Subjects { get; set; } = [];

    public List<SourceSearch> Searches { get; set; } = [];
}
