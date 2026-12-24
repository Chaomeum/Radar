namespace Radar.Api.Infrastructure.Persistence;

/// <summary>A notification for an application (of a screening it created, or of a monitoring run), retried with backoff until it is delivered.</summary>
public sealed class WebhookDelivery
{
    public Guid Id { get; set; }

    public Guid TenantId { get; set; }

    public Guid ApplicationId { get; set; }

    public Guid? ScreeningRequestId { get; set; }

    public required string EventType { get; set; }

    public required string Payload { get; set; }

    public WebhookStatus Status { get; set; }

    public int Attempts { get; set; }

    public DateTimeOffset NextAttemptAt { get; set; }

    public int? LastStatusCode { get; set; }

    public string? LastError { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset? DeliveredAt { get; set; }
}
