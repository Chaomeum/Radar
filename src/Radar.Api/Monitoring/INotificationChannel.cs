namespace Radar.Api.Monitoring;

/// <summary>
/// A way to tell a client something. A channel only stages its work in the database context; the caller saves it, so the notification and
/// the change that caused it commit together. Email is not a channel yet: it would be another implementation.
/// </summary>
public interface INotificationChannel
{
    /// <summary>Whether this channel carries messages of the type.</summary>
    /// <param name="type">One of <see cref="NotificationTypes"/>.</param>
    /// <returns>true when <see cref="PublishAsync"/> should receive it.</returns>
    bool Handles(string type);

    /// <summary>Stages the message in the channel.</summary>
    /// <param name="message">What to tell.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>A task that ends when the message is staged.</returns>
    Task PublishAsync(NotificationMessage message, CancellationToken cancellationToken);
}
