using System.Net;
using System.Net.Sockets;
using Radar.Api.Notifications;

namespace Radar.UnitTests.Notifications;

public sealed class WebhookConnectorTests
{
    [Fact]
    public async Task a_host_that_resolves_public_the_first_time_and_private_the_second_is_blocked_on_the_second()
    {
        var calls = 0;
        var connector = new WebhookConnector(
            allowLocalReceivers: false,
            (_, _) => Task.FromResult(new[] { IPAddress.Parse(Interlocked.Increment(ref calls) == 1 ? "8.8.8.8" : "10.0.0.7") }));

        Assert.NotEmpty(await connector.ResolveAllowedAsync("rebind.example.com", CancellationToken.None));
        await Assert.ThrowsAsync<BlockedWebhookAddressException>(() => connector.ResolveAllowedAsync("rebind.example.com", CancellationToken.None));
    }

    [Fact]
    public async Task a_host_with_any_private_address_among_public_ones_is_blocked()
    {
        var connector = new WebhookConnector(false, (_, _) => Task.FromResult(new[] { IPAddress.Parse("8.8.8.8"), IPAddress.Parse("192.168.0.9") }));

        await Assert.ThrowsAsync<BlockedWebhookAddressException>(() => connector.ResolveAllowedAsync("mixed.example.com", CancellationToken.None));
    }

    [Theory]
    [InlineData("169.254.169.254")]
    [InlineData("[::1]")]
    [InlineData("[::ffff:10.0.0.1]")]
    public async Task an_address_written_as_the_host_is_checked_without_dns(string host)
    {
        var connector = new WebhookConnector(false, (_, _) => throw new InvalidOperationException("DNS must not be used"));

        await Assert.ThrowsAsync<BlockedWebhookAddressException>(() => connector.ResolveAllowedAsync(host, CancellationToken.None));
    }

    [Fact]
    public async Task the_client_does_not_connect_to_loopback_and_reports_the_block_without_remote_text()
    {
        using var client = new HttpClient(new WebhookConnector(allowLocalReceivers: false).CreateHandler());

        var failure = await Assert.ThrowsAsync<HttpRequestException>(() => client.PostAsync("http://127.0.0.1:9/hook", new StringContent("{}")));

        Assert.IsType<BlockedWebhookAddressException>(failure.InnerException);
        Assert.DoesNotContain("127.0.0.1", WebhookDispatcher.DescribeFailure(failure).Error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task a_redirect_is_not_followed()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var server = Task.Run(async () =>
        {
            using var connection = await listener.AcceptTcpClientAsync();
            var stream = connection.GetStream();
            _ = await stream.ReadAsync(new byte[4096]);
            await stream.WriteAsync("HTTP/1.1 302 Found\r\nLocation: http://169.254.169.254/latest\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"u8.ToArray());
        });
        using var client = new HttpClient(new WebhookConnector(allowLocalReceivers: true).CreateHandler());

        using var response = await client.PostAsync(new Uri($"http://127.0.0.1:{port}/hook"), new StringContent("{}"));
        await server;

        Assert.Equal(HttpStatusCode.Found, response.StatusCode);
    }

    [Fact]
    public void the_stored_error_of_a_failed_connection_never_carries_the_message_of_the_exception()
    {
        var outcome = WebhookDispatcher.DescribeFailure(new HttpRequestException("No such host is known: secret.internal.corp:8443"));

        Assert.DoesNotContain("internal", outcome.Error, StringComparison.Ordinal);
        Assert.False(outcome.Final);
    }
}
