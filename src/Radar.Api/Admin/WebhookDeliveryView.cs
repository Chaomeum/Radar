using Radar.Api.Infrastructure.Persistence;

namespace Radar.Api.Admin;

/// <summary>A webhook delivery as the administrator sees it: where it stands and why it failed.</summary>
/// <param name="Id">Delivery id (the same one the application receives in X-Radar-Delivery).</param>
/// <param name="ApplicationCode">Application that is notified.</param>
/// <param name="TenantCode">Tenant the search belongs to.</param>
/// <param name="ScreeningId">Screening that originated the notification; null for the events of a monitoring run.</param>
/// <param name="EventType">Event type (screening.completed, screening.cancelled, screening.expired, monitoring.run.completed or supplier.findings.changed).</param>
/// <param name="Status">Pending, Delivered or Failed.</param>
/// <param name="Attempts">Attempts made.</param>
/// <param name="LastStatusCode">Last HTTP code the application answered with, if it answered.</param>
/// <param name="LastError">Reason for the last failure, as fixed text; Radar does not store the response body.</param>
/// <param name="NextAttemptAt">When it will be retried (if Pending).</param>
/// <param name="CreatedAt">When it was created.</param>
/// <param name="DeliveredAt">When it was delivered, if it was.</param>
public sealed record WebhookDeliveryView(
    Guid Id,
    string ApplicationCode,
    string TenantCode,
    Guid? ScreeningId,
    string EventType,
    WebhookStatus Status,
    int Attempts,
    int? LastStatusCode,
    string? LastError,
    DateTimeOffset NextAttemptAt,
    DateTimeOffset CreatedAt,
    DateTimeOffset? DeliveredAt);
