using System.Text.Json;
using Radar.Api.Admin;

namespace Radar.UnitTests.Admin;

public sealed class SourceSettingsRulesTests
{
    private const string Stored = """{"tokenUrl":"https://api.example.pe/token","apiUrl":"https://api.example.pe/v1","password":"s3cret","clientSecret":"abc","maxSanctions":20}""";

    private static JsonElement Json(string text) => JsonDocument.Parse(text).RootElement.Clone();

    private static string Apply(string incoming, string? stored = Stored, params string[] allowedHosts) =>
        SourceSettingsRules.Apply(Json(incoming), stored, allowedHosts);

    [Fact]
    public void secrets_are_masked_in_what_the_admin_sees()
    {
        var shown = SourceSettingsRules.Redact(Json(Stored));

        Assert.Equal(SourceSettingsRules.Mask, shown.GetProperty("password").GetString());
        Assert.Equal(SourceSettingsRules.Mask, shown.GetProperty("clientSecret").GetString());
        Assert.Equal("https://api.example.pe/token", shown.GetProperty("tokenUrl").GetString());
        Assert.Equal(20, shown.GetProperty("maxSanctions").GetInt32());
        Assert.DoesNotContain("s3cret", shown.GetRawText(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("username")]
    [InlineData("user")]
    [InlineData("clientId")]
    [InlineData("client_id")]
    [InlineData("login")]
    public void identifier_like_settings_are_masked_and_a_masked_one_sent_back_keeps_its_value(string key)
    {
        var stored = $$"""{"{{key}}":"someone-42","userAgent":"Mozilla"}""";

        var shown = SourceSettingsRules.Redact(Json(stored));
        var saved = Json(Apply($$"""{"{{key}}":"********","userAgent":"Mozilla"}""", stored));

        Assert.Equal(SourceSettingsRules.Mask, shown.GetProperty(key).GetString());
        Assert.Equal("Mozilla", shown.GetProperty("userAgent").GetString());
        Assert.Equal("someone-42", saved.GetProperty(key).GetString());
    }

    [Fact]
    public void the_address_keys_are_the_urls_and_the_keys_ending_in_url()
    {
        var addresses = SourceSettingsRules.Addresses(Json("""{"listUrl":"https://api.example.pe/l","note":"https://api.example.pe/n","name":"x","empty":"","nested":{"homeUrl":""},"items":[{"u":"http://api.example.pe/i"}],"password":"s3cret","maxSanctions":5}"""));

        Assert.Equal(
            ["items[0].u", "listUrl", "nested.homeUrl", "note"],
            addresses.Select(address => address.Key).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void a_masked_secret_sent_back_keeps_the_stored_value()
    {
        var saved = Json(Apply("""{"tokenUrl":"https://api.example.pe/token","password":"********","clientSecret":"new","maxSanctions":5}"""));

        Assert.Equal("s3cret", saved.GetProperty("password").GetString());
        Assert.Equal("new", saved.GetProperty("clientSecret").GetString());
        Assert.Equal(5, saved.GetProperty("maxSanctions").GetInt32());
    }

    [Fact]
    public void a_host_the_source_already_uses_is_accepted() =>
        Assert.Contains("api.example.pe/v2", Apply("""{"apiUrl":"https://api.example.pe/v2"}"""), StringComparison.Ordinal);

    [Theory]
    [InlineData("""{"apiUrl":"https://attacker.example/v1"}""")]
    [InlineData("""{"apiUrl":"http://169.254.169.254/latest"}""")]
    [InlineData("""{"apiUrl":"http://127.0.0.1:8080/"}""")]
    [InlineData("""{"apiUrl":"ftp://api.example.pe/v1"}""")]
    [InlineData("""{"apiUrl":"https://user:pass@api.example.pe/v1"}""")]
    [InlineData("""{"nested":{"listUrl":"https://attacker.example/x"}}""")]
    public void a_url_to_another_host_or_a_private_address_is_rejected(string incoming) =>
        Assert.ThrowsAny<Exception>(() => Apply(incoming));

    [Fact]
    public void a_host_the_operator_allows_is_accepted() =>
        Assert.Contains("other.example.org", Apply("""{"apiUrl":"https://other.example.org/x"}""", Stored, "other.example.org"), StringComparison.Ordinal);

    [Fact]
    public void a_private_address_is_rejected_even_if_the_operator_lists_it() =>
        Assert.ThrowsAny<Exception>(() => Apply("""{"apiUrl":"http://10.0.0.5/x"}""", Stored, "10.0.0.5"));
}
