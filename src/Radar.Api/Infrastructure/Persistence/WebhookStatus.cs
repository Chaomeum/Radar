namespace Radar.Api.Infrastructure.Persistence;

/// <summary>State of a webhook delivery.</summary>
public enum WebhookStatus
{
    Pending,
    Delivered,
    Failed,
}
