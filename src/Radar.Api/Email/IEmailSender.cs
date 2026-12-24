namespace Radar.Api.Email;

/// <summary>Sends one email through a provider (SendGrid, or a folder of files in development).</summary>
public interface IEmailSender
{
    /// <summary>Sends the email.</summary>
    /// <param name="message">What to send.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The outcome; it never throws for a provider failure.</returns>
    Task<EmailSendResult> SendAsync(EmailMessage message, CancellationToken cancellationToken);
}
