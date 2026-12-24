using System.Net;
using System.Net.Sockets;
using Radar.Contracts;

namespace Radar.Api.Notifications;

/// <summary>
/// Opens the connections of the webhook client. It resolves the host once, refuses it unless every address is public (or
/// loopback when local receivers are allowed) and connects to those very addresses, so the check cannot be skipped by
/// changing DNS between the check and the connection (rebinding).
/// </summary>
public sealed class WebhookConnector(bool allowLocalReceivers, Func<string, CancellationToken, Task<IPAddress[]>>? resolver = null)
{
    private readonly Func<string, CancellationToken, Task<IPAddress[]>> _resolver = resolver ?? ResolveWithDns;

    /// <summary>Whether every address may be called.</summary>
    /// <param name="addresses">The addresses of a host.</param>
    /// <param name="allowLocalReceivers">Whether loopback receivers are allowed (development only).</param>
    /// <returns><see langword="true"/> if there is at least one address and all of them are allowed.</returns>
    public static bool AreAllowed(IReadOnlyCollection<IPAddress> addresses, bool allowLocalReceivers)
    {
        ArgumentNullException.ThrowIfNull(addresses);
        return addresses.Count > 0
            && addresses.All(address => PublicAddressPolicy.IsPublic(address) || (allowLocalReceivers && IPAddress.IsLoopback(address)));
    }

    /// <summary>The handler of the webhook client: no proxy, no redirects, and the address check on connect.</summary>
    /// <returns>The handler.</returns>
    public SocketsHttpHandler CreateHandler() => new()
    {
        AllowAutoRedirect = false,
        UseProxy = false,
        UseCookies = false,
        ConnectTimeout = TimeSpan.FromSeconds(5),
        PooledConnectionLifetime = TimeSpan.FromMinutes(2),
        ConnectCallback = ConnectAsync,
    };

    internal static Task<IPAddress[]> ResolveWithDns(string host, CancellationToken cancellationToken) =>
        Dns.GetHostAddressesAsync(host, cancellationToken);

    /// <summary>Resolves the host and refuses it unless every address may be called.</summary>
    /// <param name="host">The host of the URL.</param>
    /// <param name="cancellationToken">Cancels the lookup.</param>
    /// <returns>The addresses to connect to.</returns>
    internal async Task<IPAddress[]> ResolveAllowedAsync(string host, CancellationToken cancellationToken)
    {
        var name = host.Trim('[', ']');
        var addresses = IPAddress.TryParse(name, out var literal) ? [literal] : await _resolver(name, cancellationToken);
        return AreAllowed(addresses, allowLocalReceivers) ? addresses : throw new BlockedWebhookAddressException();
    }

    private async ValueTask<Stream> ConnectAsync(SocketsHttpConnectionContext context, CancellationToken cancellationToken)
    {
        var addresses = await ResolveAllowedAsync(context.DnsEndPoint.Host, cancellationToken);
        var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        try
        {
            await socket.ConnectAsync(addresses, context.DnsEndPoint.Port, cancellationToken);
            return new NetworkStream(socket, ownsSocket: true);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }
}
