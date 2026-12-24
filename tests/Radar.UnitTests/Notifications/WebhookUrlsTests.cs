using System.Net;
using Radar.Api.Notifications;

namespace Radar.UnitTests.Notifications;

public sealed class WebhookUrlsTests
{
    [Theory]
    [InlineData("https://hooks.example.com/radar")]
    [InlineData("https://8.8.8.8/radar")]
    [InlineData("https://[2606:4700::1111]/radar")]
    public void a_public_https_url_is_allowed(string url) =>
        Assert.True(WebhookUrls.IsAllowed(new Uri(url)));

    [Theory]
    [InlineData("https://127.0.0.1/x")]
    [InlineData("https://10.0.0.5/x")]
    [InlineData("https://172.16.4.1/x")]
    [InlineData("https://192.168.1.10/x")]
    [InlineData("https://169.254.169.254/latest/meta-data")]
    [InlineData("https://100.64.0.1/x")]
    [InlineData("https://[::1]/x")]
    [InlineData("https://[fc00::1]/x")]
    [InlineData("https://[fe80::1]/x")]
    [InlineData("https://[::ffff:10.0.0.1]/x")]
    [InlineData("https://[::ffff:169.254.169.254]/x")]
    [InlineData("https://[64:ff9b::a00:1]/x")]
    [InlineData("https://[2002:a00:1::]/x")]
    [InlineData("https://localhost/x")]
    public void a_url_that_names_a_private_loopback_or_metadata_address_is_rejected(string url) =>
        Assert.False(WebhookUrls.IsAllowed(new Uri(url)));

    [Theory]
    [InlineData("http://hooks.example.com/x")]
    [InlineData("http://localhost:5299/x")]
    [InlineData("ftp://hooks.example.com/x")]
    [InlineData("https://user:pass@hooks.example.com/x")]
    public void plain_http_other_schemes_and_credentials_are_rejected_by_default(string url) =>
        Assert.False(WebhookUrls.IsAllowed(new Uri(url)));

    [Fact]
    public void local_receivers_are_allowed_only_when_the_option_is_on()
    {
        Assert.True(WebhookUrls.IsAllowed(new Uri("http://localhost:5299/radar"), allowLocalReceivers: true));
        Assert.True(WebhookUrls.IsAllowed(new Uri("http://127.0.0.1:5299/radar"), allowLocalReceivers: true));
        Assert.False(WebhookUrls.IsAllowed(new Uri("http://10.0.0.5/radar"), allowLocalReceivers: true));
        Assert.False(WebhookUrls.IsAllowed(new Uri("https://169.254.169.254/x"), allowLocalReceivers: true));
    }

    [Fact]
    public async Task a_host_name_that_resolves_to_a_private_address_is_rejected_at_registration()
    {
        var url = new Uri("https://internal.example.com/x");

        Assert.False(await WebhookUrls.EnsureResolvesToPublicAsync(url, false, Resolver("10.1.2.3"), CancellationToken.None));
        Assert.False(await WebhookUrls.EnsureResolvesToPublicAsync(url, false, Resolver("8.8.8.8", "169.254.169.254"), CancellationToken.None));
        Assert.True(await WebhookUrls.EnsureResolvesToPublicAsync(url, false, Resolver("8.8.8.8"), CancellationToken.None));
    }

    private static Func<string, CancellationToken, Task<IPAddress[]>> Resolver(params string[] addresses) =>
        (_, _) => Task.FromResult(addresses.Select(IPAddress.Parse).ToArray());
}
