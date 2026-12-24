using Microsoft.Extensions.Options;
using Radar.Api.Infrastructure.Persistence;

namespace Radar.Api.Email;

/// <summary>
/// The only way to email a portal user. It stages the email in the queue of <see cref="EmailDelivery"/> without saving, so the email commits in the same
/// SaveChanges as the change it reports; <see cref="EmailDispatcher"/> sends it. It stages nothing while <see cref="EmailOptions.UserNotifications"/> is off
/// or the email channel is not configured. The dedup key and its unique index keep one event from being queued twice.
/// </summary>
public sealed class UserEmailNotifier(RadarDbContext db, IOptions<EmailOptions> options, IServiceProvider services, TimeProvider clock)
{
    /// <summary>Stages the email of an event.</summary>
    /// <typeparam name="TEvent">The event; it needs a registered <see cref="IEmailTemplate{TEvent}"/>.</typeparam>
    /// <param name="notification">The event.</param>
    /// <returns>Whether an email was staged.</returns>
    public bool Stage<TEvent>(TEvent notification)
        where TEvent : IUserEmailEvent
    {
        ArgumentNullException.ThrowIfNull(notification);
        var settings = options.Value;
        if (!settings.UserNotifications || !settings.IsConfigured)
        {
            return false;
        }

        var content = ((IEmailTemplate<TEvent>)services.GetService(typeof(IEmailTemplate<TEvent>))!).Build(notification, settings.PortalBaseUrl);
        var now = clock.GetUtcNow();
        db.EmailDeliveries.Add(new EmailDelivery
        {
            Id = Guid.CreateVersion7(),
            UserId = notification.UserId,
            DedupKey = notification.DedupKey,
            Recipient = notification.Recipient,
            Subject = content.Subject,
            TextBody = content.Text,
            HtmlBody = content.Html,
            Status = EmailStatus.Pending,
            NextAttemptAt = now,
            CreatedAt = now,
        });
        return true;
    }
}
