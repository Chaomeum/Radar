using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Radar.Contracts;
using Radar.Sources;
using Radar.Sources.Web;

namespace Radar.UnitTests.Sources;

/// <summary>Whose fault a failed attempt was, decided from the evidence the attempt left.</summary>
public sealed class SourceFaultClassifierTests
{
    [Theory]
    [InlineData(SocketError.HostNotFound, SourceFaultKinds.Network, SourceCallPhases.Dns)]
    [InlineData(SocketError.TryAgain, SourceFaultKinds.Network, SourceCallPhases.Dns)]
    [InlineData(SocketError.ConnectionRefused, SourceFaultKinds.SourceDown, SourceCallPhases.Connect)]
    [InlineData(SocketError.ConnectionReset, SourceFaultKinds.SourceDown, SourceCallPhases.Request)]
    [InlineData(SocketError.NetworkUnreachable, SourceFaultKinds.Network, SourceCallPhases.Connect)]
    [InlineData(SocketError.TimedOut, SourceFaultKinds.Network, SourceCallPhases.Connect)]
    [InlineData(SocketError.Fault, SourceFaultKinds.Unknown, SourceCallPhases.Connect)]
    public void a_socket_error_inside_an_http_failure_is_classified_by_its_error_code(SocketError error, string kind, string phase)
    {
        var exception = new HttpRequestException("failed", new SocketException((int)error), null);

        var fault = SourceFaultClassifier.Classify(exception);

        Assert.NotNull(fault);
        Assert.Equal(kind, fault.Kind);
        Assert.Equal(phase, fault.Phase);
        Assert.Equal($"SocketException:{error}", fault.ExceptionType);
    }

    [Fact]
    public void a_closed_loopback_port_is_the_source_refusing_the_connection()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();

        var exception = Record.Exception(() => new TcpClient().Connect(IPAddress.Loopback, port));

        var fault = SourceFaultClassifier.Classify(exception);
        Assert.NotNull(fault);
        Assert.Equal(SourceFaultKinds.SourceDown, fault.Kind);
        Assert.Equal(SourceCallPhases.Connect, fault.Phase);
    }

    [Fact]
    public async Task a_certificate_that_cannot_be_validated_is_a_tls_fault()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            var port = ((IPEndPoint)listener.LocalEndpoint).Port;
            var accepting = Task.Run(async () =>
            {
                using var server = await listener.AcceptTcpClientAsync();
                using var key = RSA.Create(2048);
                var request = new CertificateRequest("CN=example.org", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
                using var created = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
                using var certificate = X509CertificateLoader.LoadPkcs12(created.Export(X509ContentType.Pfx), null);
                using var ssl = new SslStream(server.GetStream());
                try
                {
                    await ssl.AuthenticateAsServerAsync(certificate);
                }
                catch (Exception exception) when (exception is IOException or AuthenticationException)
                {
                    // The client rejects the self-signed certificate and closes the handshake.
                }
            });

            var exception = await Record.ExceptionAsync(async () =>
            {
                using var client = new TcpClient();
                await client.ConnectAsync(IPAddress.Loopback, port);
                using var ssl = new SslStream(client.GetStream());
                await ssl.AuthenticateAsClientAsync("example.org");
            });
            await accepting;

            Assert.IsAssignableFrom<AuthenticationException>(exception);
            var fault = SourceFaultClassifier.Classify(new HttpRequestException("failed", exception, null));
            Assert.NotNull(fault);
            Assert.Equal(SourceFaultKinds.Tls, fault.Kind);
            Assert.Equal(SourceCallPhases.Tls, fault.Phase);
        }
        finally
        {
            listener.Stop();
        }
    }

    [Fact]
    public void a_blocked_address_is_our_own_policy_and_not_the_sources_fault()
    {
        var fault = SourceFaultClassifier.Classify(new HttpRequestException("failed", new SafeWebFetcher.BlockedAddressException("blocked"), null));

        Assert.NotNull(fault);
        Assert.Equal(SourceFaultKinds.Ours, fault.Kind);
        Assert.Equal(SourceCallPhases.Dns, fault.Phase);
    }

    [Theory]
    [InlineData(HttpRequestError.NameResolutionError, SourceFaultKinds.Network, SourceCallPhases.Dns)]
    [InlineData(HttpRequestError.ConnectionError, SourceFaultKinds.Network, SourceCallPhases.Connect)]
    [InlineData(HttpRequestError.SecureConnectionError, SourceFaultKinds.Tls, SourceCallPhases.Tls)]
    [InlineData(HttpRequestError.InvalidResponse, SourceFaultKinds.SourceDown, SourceCallPhases.Response)]
    public void an_http_request_error_without_a_socket_cause_is_classified_by_its_error(HttpRequestError error, string kind, string phase)
    {
        var fault = SourceFaultClassifier.Classify(new HttpRequestException(error, "failed"));

        Assert.NotNull(fault);
        Assert.Equal(kind, fault.Kind);
        Assert.Equal(phase, fault.Phase);
    }

    [Fact]
    public void an_exception_that_says_nothing_has_no_fault()
    {
        Assert.Null(SourceFaultClassifier.Classify(new InvalidOperationException("boom")));
        Assert.Null(SourceFaultClassifier.Classify(null));
    }

    [Theory]
    [InlineData(401, SourceFaultKinds.Blocked)]
    [InlineData(403, SourceFaultKinds.Blocked)]
    [InlineData(429, SourceFaultKinds.Blocked)]
    [InlineData(404, SourceFaultKinds.Changed)]
    [InlineData(408, SourceFaultKinds.SourceDown)]
    [InlineData(500, SourceFaultKinds.SourceDown)]
    [InlineData(503, SourceFaultKinds.SourceDown)]
    [InlineData(302, SourceFaultKinds.Unknown)]
    public void an_http_status_is_classified_by_what_the_source_answered(int status, string kind)
    {
        var fault = SourceFaultClassifier.FromHttpStatus(status);

        Assert.Equal(kind, fault.Kind);
        Assert.Equal(SourceCallPhases.Response, fault.Phase);
        Assert.Equal($"HttpStatus:{status}", fault.ExceptionType);
    }

    [Theory]
    [InlineData("Page.GotoAsync: net::ERR_NAME_NOT_RESOLVED at https://example.org/", SourceFaultKinds.Network, SourceCallPhases.Dns)]
    [InlineData("net::ERR_CONNECTION_REFUSED", SourceFaultKinds.SourceDown, SourceCallPhases.Connect)]
    [InlineData("net::ERR_CERT_DATE_INVALID", SourceFaultKinds.Tls, SourceCallPhases.Tls)]
    [InlineData("net::ERR_SSL_PROTOCOL_ERROR", SourceFaultKinds.Tls, SourceCallPhases.Tls)]
    [InlineData("net::ERR_SOMETHING_NEW", SourceFaultKinds.Unknown, null)]
    public void a_browser_error_is_classified_by_its_net_error_name(string message, string kind, string? phase)
    {
        var fault = SourceFaultClassifier.FromBrowserError(message);

        Assert.NotNull(fault);
        Assert.Equal(kind, fault.Kind);
        Assert.Equal(phase, fault.Phase);
        Assert.DoesNotContain("example.org", fault.ExceptionType);
    }

    [Fact]
    public void a_browser_error_without_a_net_error_name_has_no_fault()
    {
        Assert.Null(SourceFaultClassifier.FromBrowserError("Target page closed"));
        Assert.Null(SourceFaultClassifier.FromBrowserError(null));
    }

    [Theory]
    [InlineData(SearchErrorCodes.ParseError, SourceFaultKinds.Changed)]
    [InlineData(SearchErrorCodes.AntiBotChallenge, SourceFaultKinds.Blocked)]
    [InlineData(SearchErrorCodes.RateLimited, SourceFaultKinds.Blocked)]
    [InlineData(SearchErrorCodes.Timeout, SourceFaultKinds.Unknown)]
    [InlineData(SearchErrorCodes.WorkerError, SourceFaultKinds.Ours)]
    public void an_error_code_without_other_evidence_gives_the_default_fault(string code, string kind)
    {
        Assert.Equal(kind, SourceFaultClassifier.ForErrorCode(code).Kind);
    }
}
