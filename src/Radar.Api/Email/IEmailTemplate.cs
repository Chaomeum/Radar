namespace Radar.Api.Email;

/// <summary>Builds the email of one kind of event. Each event has exactly one template; the frame comes from <see cref="EmailLayout"/>.</summary>
/// <typeparam name="TEvent">The event the email reports.</typeparam>
public interface IEmailTemplate<in TEvent>
{
    /// <summary>Builds the Spanish content. It may link only to the portal.</summary>
    /// <param name="notification">The event.</param>
    /// <param name="portalBaseUrl">Absolute base URL of the portal, with its path prefix if any.</param>
    /// <returns>Subject, text and HTML.</returns>
    EmailContent Build(TEvent notification, string portalBaseUrl);
}
