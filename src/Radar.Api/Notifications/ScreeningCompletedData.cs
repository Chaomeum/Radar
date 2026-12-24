using System.Text.Json;
using System.Text.Json.Serialization;
using Radar.Api.Domain.Screening;
using Radar.Api.Infrastructure.Persistence;
using Radar.Api.Screening;
using Radar.Contracts;

namespace Radar.Api.Notifications;

/// <summary>The screening that ended.</summary>
/// <param name="ScreeningId">Id of the screening.</param>
/// <param name="ExternalReference">The reference the application sent, as it came.</param>
/// <param name="Status"><c>Completed</c>, or <c>CompletedWithErrors</c> when a search failed, expired or was cancelled.</param>
/// <param name="Summary">How its searches ended.</param>
/// <param name="Links">Absolute URLs to read the screening and its results (relative to the API when the public base URL is not configured).</param>
public sealed record ScreeningCompletedData(Guid ScreeningId, string? ExternalReference, ScreeningStatus Status, ScreeningSummary Summary, ScreeningLinks Links);
