namespace Radar.Api.Notifications;

/// <summary>The host of a webhook resolves to an address Radar must not call.</summary>
public sealed class BlockedWebhookAddressException : Exception
{
    /// <summary>Creates the exception.</summary>
    public BlockedWebhookAddressException()
        : base("The webhook host does not resolve only to public addresses.")
    {
    }
}
