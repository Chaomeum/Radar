using System.Net;
using System.Net.Sockets;
using Radar.Contracts;

namespace Radar.Api.Notifications;

/// <summary>Which webhook URLs Radar calls.</summary>
public static class WebhookUrls
{
    /// <summary>
    /// Only https to a public host. <c>http</c> to the machine itself is allowed only when <paramref name="allowLocalReceivers"/>
    /// is on (a receiver on the developer's machine). An address written in the URL must be public; a host name is checked
    /// when it is registered (<see cref="EnsureResolvesToPublicAsync"/>) and again on every connection
    /// (<see cref="WebhookConnector"/>), so a host that later resolves to a private address is not called.
    /// </summary>
    /// <param name="uri">The URL of the webhook.</param>
    /// <param name="allowLocalReceivers">Whether loopback receivers are allowed (development only).</param>
    /// <returns><see langword="true"/> if Radar may call it.</returns>
    public static bool IsAllowed(Uri uri, bool allowLocalReceivers = false)
    {
        ArgumentNullException.ThrowIfNull(uri);
        if (!uri.IsAbsoluteUri || !string.IsNullOrEmpty(uri.UserInfo) || string.IsNullOrEmpty(uri.Host))
        {
            return false;
        }

        if (uri.Scheme == Uri.UriSchemeHttp)
        {
            return allowLocalReceivers && uri.IsLoopback;
        }

        if (uri.Scheme != Uri.UriSchemeHttps)
        {
            return false;
        }

        if (IPAddress.TryParse(uri.Host.Trim('[', ']'), out var literal))
        {
            return PublicAddressPolicy.IsPublic(literal) || (allowLocalReceivers && IPAddress.IsLoopback(literal));
        }

        return !uri.IsLoopback || allowLocalReceivers;
    }

    /// <summary>
    /// Whether the host of the URL resolves only to addresses Radar may call. Used when a URL is registered; delivery checks
    /// again on connect, because DNS can change in between.
    /// </summary>
    /// <param name="uri">The URL, already accepted by <see cref="IsAllowed"/>.</param>
    /// <param name="allowLocalReceivers">Whether loopback receivers are allowed (development only).</param>
    /// <param name="resolver">Resolves a host name; <see langword="null"/> uses DNS.</param>
    /// <param name="cancellationToken">Cancels the lookup.</param>
    /// <returns><see langword="true"/> if every address of the host is allowed.</returns>
    public static async Task<bool> EnsureResolvesToPublicAsync(
        Uri uri,
        bool allowLocalReceivers,
        Func<string, CancellationToken, Task<IPAddress[]>>? resolver,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(uri);
        try
        {
            var addresses = await (resolver ?? WebhookConnector.ResolveWithDns)(uri.Host.Trim('[', ']'), cancellationToken);
            return WebhookConnector.AreAllowed(addresses, allowLocalReceivers);
        }
        catch (SocketException)
        {
            return false;
        }
    }
}
