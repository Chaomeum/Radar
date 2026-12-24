using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Radar.Api.Infrastructure.Persistence;
using Radar.Api.Tenancy;

namespace Radar.Api.Email;

/// <summary>
/// Sends a test email right away (not through the retry queue) so the configuration can be checked without waiting for a run.
/// It goes to the first address of the monitoring settings, or else to the person who asks, and leaves a delivery as trace.
/// </summary>
public sealed class EmailTestService(RadarDbContext db, RequestContext context, IEmailSender sender, IOptions<EmailOptions> options, TimeProvider clock)
{
    /// <summary>Sends the test email.</summary>
    /// <param name="cancellationToken">Cancels the operation.</param>
    public async Task<EmailTestResult> SendAsync(CancellationToken cancellationToken)
    {
        var (subject, text, html) = MonitoringEmailTemplate.BuildTest(options.Value.PortalBaseUrl);
        var status = options.Value.Describe();
        if (status.Issue is not (EmailConfigurationIssue.Ready or EmailConfigurationIssue.FileProvider))
        {
            return new EmailTestResult(false, null, status.Issue.ToString(), "The email channel is not configured: " + string.Join(", ", status.MissingSettings) + ".");
        }

        var stored = await db.MonitoringPlans.AsNoTracking().OrderByDescending(plan => plan.IsDefault).ThenBy(plan => plan.CreatedAt).Select(plan => plan.NotifyEmails).FirstOrDefaultAsync(cancellationToken);
        var recipient = EmailAddresses.Split(stored).FirstOrDefault() ?? (context.Actor is { } actor && actor.Contains('@', StringComparison.Ordinal) ? actor : null);
        if (recipient is null)
        {
            return new EmailTestResult(false, null, "NoRecipients", "There is no address to send the test to: add a recipient to the monitoring settings.");
        }

        var now = clock.GetUtcNow();
        var delivery = new EmailDelivery
        {
            Id = Guid.CreateVersion7(),
            TenantId = context.RequiredTenantId,
            Recipient = recipient,
            Subject = subject,
            TextBody = text,
            HtmlBody = html,
            Attempts = 1,
            NextAttemptAt = now,
            CreatedAt = now,
        };
        var result = await sender.SendAsync(new EmailMessage(delivery.Id, recipient, subject, text, html), cancellationToken);
        delivery.Status = result.Succeeded ? EmailStatus.Sent : EmailStatus.Failed;
        delivery.SentAt = result.Succeeded ? now : null;
        delivery.LastError = ColumnLengths.Cut(result.Error, ColumnLengths.LastError);
        db.EmailDeliveries.Add(delivery);
        await db.SaveChangesAsync(cancellationToken);
        return result.Succeeded
            ? new EmailTestResult(true, recipient, null, null)
            : new EmailTestResult(false, recipient, "ProviderFailed", result.Error);
    }
}
