namespace Radar.Api.Monitoring;

/// <summary>The body of a webhook about monitoring; it has the shape of the screening events, with the data of its type.</summary>
/// <param name="Version">Version of this body.</param>
/// <param name="Id">Id of the delivery, the same in every retry.</param>
/// <param name="Type"><c>monitoring.run.completed</c> or <c>supplier.findings.changed</c>.</param>
/// <param name="OccurredAt">When the event happened.</param>
/// <param name="Tenant">Code of the tenant.</param>
/// <param name="Data">A <see cref="MonitoringRunCompletedData"/> or a <see cref="SupplierFindingsChangedData"/>.</param>
public sealed record MonitoringWebhookEvent(int Version, Guid Id, string Type, DateTimeOffset OccurredAt, string Tenant, object Data);
