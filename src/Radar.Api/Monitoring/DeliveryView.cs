namespace Radar.Api.Monitoring;

/// <summary>One email of monitoring, as the client audits it.</summary>
/// <param name="Id">Id of the delivery.</param>
/// <param name="CreatedAt">When it was queued (UTC).</param>
/// <param name="SentAt">When the provider accepted it (UTC); null while pending or failed.</param>
/// <param name="Recipient">Address it goes to.</param>
/// <param name="Channel">Channel, Email.</param>
/// <param name="Status">Pending, Sent or Failed.</param>
/// <param name="Subject">Subject of the message.</param>
/// <param name="MonitoringRunId">Run it reports.</param>
/// <param name="AttachmentName">File name of the attached Excel, if any.</param>
/// <param name="Attempts">Delivery attempts so far.</param>
public sealed record DeliveryView(
    Guid Id,
    DateTimeOffset CreatedAt,
    DateTimeOffset? SentAt,
    string Recipient,
    string Channel,
    string Status,
    string Subject,
    Guid? MonitoringRunId,
    string? AttachmentName,
    int Attempts);
