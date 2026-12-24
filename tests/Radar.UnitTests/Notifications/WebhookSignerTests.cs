using Radar.Api.Notifications;

namespace Radar.UnitTests.Notifications;

public sealed class WebhookSignerTests
{
    private const string Secret = "whsec_test";
    private const long Timestamp = 1767225600;
    private const string Body = """{"event":"screening.completed"}""";

    // HMAC-SHA256 of "1767225600.{body}" with the secret, computed outside .NET (Python hmac and PowerShell).
    private const string Expected = "sha256=80c0b297f35937f7a1bcff4a6a4223bf32767169b07dc51222c2f51205e6d6fe";

    [Fact]
    public void signs_the_timestamp_and_the_body_with_hmac_sha256()
    {
        Assert.Equal(Expected, WebhookSigner.Sign(Secret, Timestamp, Body));
    }

    [Fact]
    public void a_receiver_only_accepts_the_signature_of_the_same_secret_timestamp_and_body()
    {
        Assert.True(WebhookSigner.Verify(Secret, Timestamp, Body, $" {Expected} "));
        Assert.False(WebhookSigner.Verify("whsec_otro", Timestamp, Body, Expected));
        Assert.False(WebhookSigner.Verify(Secret, Timestamp + 1, Body, Expected));
        Assert.False(WebhookSigner.Verify(Secret, Timestamp, Body + " ", Expected));
        Assert.False(WebhookSigner.Verify(Secret, Timestamp, Body, null));
    }

    [Fact]
    public void during_a_rotation_the_header_carries_both_signatures_and_either_secret_verifies_it()
    {
        var header = WebhookSigner.SignAll(["whsec_nuevo", Secret], Timestamp, Body);

        Assert.Equal($"{WebhookSigner.Sign("whsec_nuevo", Timestamp, Body)},{Expected}", header);
        Assert.True(WebhookSigner.Verify("whsec_nuevo", Timestamp, Body, header));
        Assert.True(WebhookSigner.Verify(Secret, Timestamp, Body, header));
        Assert.False(WebhookSigner.Verify("whsec_otro", Timestamp, Body, header));
    }

    [Fact]
    public void the_key_id_names_each_secret_without_revealing_it()
    {
        var ids = WebhookSigner.KeyIds(["whsec_nuevo", Secret]).Split(',');

        Assert.Equal([WebhookSigner.KeyId("whsec_nuevo"), WebhookSigner.KeyId(Secret)], ids);
        Assert.NotEqual(ids[0], ids[1]);
        Assert.All(ids, id => Assert.Matches("^[0-9a-f]{8}$", id));
        Assert.DoesNotContain(Secret, string.Join(',', ids));
    }
    [Fact]
    public void a_secret_is_required()
    {
        Assert.Throws<ArgumentException>(() => WebhookSigner.Sign(string.Empty, Timestamp, Body));
    }

    [Theory]
    [InlineData(0, 5)]
    [InlineData(1, 5)]
    [InlineData(2, 10)]
    [InlineData(3, 20)]
    [InlineData(10, 2560)]
    [InlineData(11, 3600)]
    [InlineData(int.MaxValue, 3600)]
    public void doubles_the_pause_after_each_failure_up_to_an_hour(int attempts, int seconds)
    {
        Assert.Equal(TimeSpan.FromSeconds(seconds), WebhookSigner.BackoffAfter(attempts));
    }
}
