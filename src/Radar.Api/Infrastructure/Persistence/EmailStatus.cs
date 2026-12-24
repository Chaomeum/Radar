namespace Radar.Api.Infrastructure.Persistence;

/// <summary>State of an email delivery.</summary>
public enum EmailStatus
{
    Pending,
    Sent,
    Failed,
}
