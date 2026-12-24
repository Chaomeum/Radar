using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Radar.Api.Infrastructure.Excel;
using Radar.Api.Infrastructure.Persistence;
using Radar.Api.Infrastructure.Security;
using Radar.Api.Monitoring;

namespace Radar.Api.Email;

/// <summary>
/// Stages one email per recipient for the summary of a monitoring run: the addresses of the client settings plus, if asked, its active
/// Client users. It stages only; the caller saves, so the emails commit with the run. Does nothing while the email channel is not configured.
/// </summary>
public sealed class EmailNotificationChannel(RadarDbContext db, IOptions<EmailOptions> options) : INotificationChannel
{
    /// <inheritdoc />
    public bool Handles(string type) => type == NotificationTypes.MonitoringRunCompleted;

    /// <inheritdoc />
    public async Task PublishAsync(NotificationMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        var settings = options.Value;
        if (!settings.IsConfigured || message.Data is not MonitoringRunCompletedData data)
        {
            return;
        }

        var recipients = await RecipientsAsync(message.TenantId, data.ScheduleId, cancellationToken);
        if (recipients.Count == 0)
        {
            return;
        }

        var clientName = await db.Tenants.AsNoTracking().Where(tenant => tenant.Id == message.TenantId).Select(tenant => tenant.Name).SingleAsync(cancellationToken);
        var changes = message.Changes ?? [];
        (EmailAttachment? File, string? Note) attachment = changes.Count == 0 ? (null, null) : await BuildAttachmentAsync(changes, data, settings, cancellationToken);
        var newMatches = changes.Sum(change => change.NewCount);
        var riskChanges = changes.Count(change => change.PreviousRiskLevel != change.RiskLevel);
        var zoneId = data.ScheduleId is { } scheduleId
            ? await db.MonitoringPlans.AsNoTracking().Where(plan => plan.Id == scheduleId).Select(plan => plan.TimeZone).FirstOrDefaultAsync(cancellationToken)
            : null;
        var (subject, text, html) = MonitoringEmailTemplate.Build(clientName, message.TenantCode, data, settings.PortalBaseUrl, newMatches, riskChanges, attachment.Note, zoneId);
        foreach (var recipient in recipients)
        {
            db.EmailDeliveries.Add(new EmailDelivery
            {
                Id = Guid.CreateVersion7(),
                TenantId = message.TenantId,
                MonitoringRunId = message.RunId,
                Recipient = recipient,
                Subject = subject,
                TextBody = text,
                HtmlBody = html,
                AttachmentName = attachment.File?.FileName,
                AttachmentContent = attachment.File?.Content,
                Status = EmailStatus.Pending,
                NextAttemptAt = message.OccurredAt,
                CreatedAt = message.OccurredAt,
            });
        }
    }

    private async Task<(EmailAttachment? File, string? Note)> BuildAttachmentAsync(IReadOnlyList<SupplierChange> changes, MonitoringRunCompletedData data, EmailOptions settings, CancellationToken cancellationToken)
    {
        var ids = changes.Select(change => change.SupplierId).Distinct().ToList();
        var documents = (await db.Suppliers.AsNoTracking().Where(supplier => ids.Contains(supplier.Id)).Select(supplier => new { supplier.Id, supplier.DocumentType, supplier.TaxId }).ToListAsync(cancellationToken))
            .ToDictionary(supplier => supplier.Id, supplier => (supplier.DocumentType, supplier.TaxId));
        var (content, rows) = MonitoringChangesWorkbook.Build(changes, documents, settings.MaxAttachmentRows);
        if (content.Length > settings.MaxAttachmentBytes)
        {
            return (null, "El detalle de los cambios es demasiado grande para adjuntarlo; consúltelo en el portal.");
        }

        var name = $"cambios-monitoreo-{data.CompletedAt:yyyyMMdd-HHmm}.xlsx";
        return (new EmailAttachment(name, TabularWorkbook.ContentType, content), $"Se adjunta el archivo {name} con solo los cambios detectados ({rows} filas).");
    }

    private async Task<List<string>> RecipientsAsync(Guid tenantId, Guid? scheduleId, CancellationToken cancellationToken)
    {
        // A run of the whole portfolio has no schedule of its own: it tells the recipients of the default one.
        var monitoring = await db.MonitoringPlans.IgnoreQueryFilters().AsNoTracking()
            .Where(candidate => candidate.TenantId == tenantId && (scheduleId != null ? candidate.Id == scheduleId : candidate.IsDefault && candidate.DeletedAt == null))
            .SingleOrDefaultAsync(cancellationToken);
        var addresses = new List<string>(EmailAddresses.Split(monitoring?.NotifyEmails));
        if (monitoring is { NotifyClientUsers: true })
        {
            addresses.AddRange(await (
                    from link in db.PortalUserTenants.AsNoTracking()
                    join user in db.PortalUsers.AsNoTracking() on link.UserId equals user.Id
                    where link.TenantId == tenantId && user.IsActive && user.Role == PortalRoles.Client
                    select user.Email)
                .ToListAsync(cancellationToken));
        }

        return [.. addresses.Select(address => address.Trim().ToLowerInvariant()).Distinct(StringComparer.Ordinal).Take(Math.Max(1, options.Value.MaxRecipients * 5))];
    }
}
