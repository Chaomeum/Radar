namespace Radar.Api.Infrastructure.Persistence;

/// <summary>An email to one recipient (about a monitoring run, or to a portal user), retried with backoff until the provider accepts it.</summary>
public sealed class EmailDelivery
{
    public Guid Id { get; set; }

    /// <summary>Client the email belongs to; null for the emails to portal users, which belong to no client.</summary>
    public Guid? TenantId { get; set; }

    public Guid? MonitoringRunId { get; set; }

    /// <summary>Portal user the email is about, when it is a notification to a user.</summary>
    public Guid? UserId { get; set; }

    /// <summary>Names the fact the email reports (for example <c>user-invited:{id}</c>); a unique index keeps it from being queued twice. Null when the run and recipient already identify it.</summary>
    public string? DedupKey { get; set; }

    public required string Recipient { get; set; }

    public required string Subject { get; set; }

    public required string TextBody { get; set; }

    public required string HtmlBody { get; set; }

    public EmailStatus Status { get; set; }

    public int Attempts { get; set; }

    public DateTimeOffset NextAttemptAt { get; set; }

    public string? LastError { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset? SentAt { get; set; }

    /// <summary>Channel the message went through; Email today.</summary>
    public string Channel { get; set; } = "Email";

    /// <summary>File name of the attachment (the Excel with the detected changes), if any; it stays as the trace after the content is dropped.</summary>
    public string? AttachmentName { get; set; }

    /// <summary>The attachment while the email is pending; cleared when it is sent.</summary>
    public byte[]? AttachmentContent { get; set; }
}
