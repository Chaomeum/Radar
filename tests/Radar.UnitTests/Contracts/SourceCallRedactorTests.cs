using System.Text.Json;
using Radar.Contracts;

namespace Radar.UnitTests.Contracts;

/// <summary>Covers <see cref="SourceCallRedactor"/> and the compatibility of the optional call log on the messages.</summary>
public sealed class SourceCallRedactorTests
{
    [Fact]
    public void a_url_is_reduced_to_its_host_without_path_query_or_credentials()
    {
        var detail = SourceCallRedactor.Detail("GET https://Api.Example.org/v1/people/ana?token=abc failed");

        Assert.Equal("GET api.example.org failed", detail);
    }

    [Fact]
    public void emails_and_long_digit_runs_are_masked()
    {
        var detail = SourceCallRedactor.Detail("document 20123456789 and phone 987654321 for ana@example.org on page 12");

        Assert.Equal("document [number] and phone [number] for [email] on page 12", detail);
    }

    [Fact]
    public void a_long_detail_is_cut_to_the_limit()
    {
        var detail = SourceCallRedactor.Detail(new string('x', 1000));

        Assert.Equal(SourceCallRedactor.MaxDetailLength, detail!.Length);
        Assert.EndsWith("...", detail);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void an_empty_detail_is_kept_as_null(string? text) => Assert.Null(SourceCallRedactor.Detail(text));

    [Theory]
    [InlineData("https://Api.Example.org/a?b=c", "api.example.org")]
    [InlineData("/relative/path", null)]
    [InlineData("ftp://example.org/file", null)]
    [InlineData(null, null)]
    public void the_host_is_taken_only_from_an_absolute_http_url(string? url, string? expected) => Assert.Equal(expected, SourceCallRedactor.HostOf(url));

    [Fact]
    public void a_failed_message_without_calls_still_deserializes()
    {
        const string json = """
            {"schemaVersion":1,"messageId":"11111111-1111-1111-1111-111111111111","searchId":"22222222-2222-2222-2222-222222222222",
             "sourceCode":"OFAC","errorCode":"Timeout","errorMessage":"slow","retryable":true,"durationMs":5,"attempts":1,
             "failedAt":"2026-01-01T00:00:00Z"}
            """;

        var message = JsonSerializer.Deserialize<SearchFailedMessage>(json, ContractJson.Options);

        Assert.NotNull(message);
        Assert.Null(message.Calls);
    }

    [Theory]
    [InlineData("Network", "Network")]
    [InlineData("SomethingElse", "Unknown")]
    [InlineData(null, null)]
    public void an_unknown_fault_kind_is_stored_as_unknown(string? value, string? expected)
    {
        Assert.Equal(expected, SourceCallRedactor.FaultKind(value));
    }

    [Theory]
    [InlineData("SocketException:HostNotFound", "SocketException:HostNotFound")]
    [InlineData("HttpStatus:503", "HttpStatus:503")]
    [InlineData("failed for https://api.example.org/x?token=abc", null)]
    [InlineData("ana@example.org", null)]
    public void an_exception_type_only_keeps_a_type_and_error_name(string value, string? expected)
    {
        Assert.Equal(expected, SourceCallRedactor.ExceptionType(value));
    }

    [Fact]
    public void an_invalid_phase_is_dropped()
    {
        Assert.Equal("Dns", SourceCallRedactor.Phase("Dns"));
        Assert.Null(SourceCallRedactor.Phase("Whenever"));
    }
}
