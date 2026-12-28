using System.Text.Json;
using Radar.Contracts;
using Radar.Sources;
using Radar.Sources.Peru;

namespace Radar.UnitTests.Sources.Peru;

public sealed class IndecopiTests
{
    [Theory]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("""{"error":"Unavailable"}""")]
    [InlineData("""{"lstDetalleCabecera":null}""")]
    [InlineData("""{"lstDetalleCabecera":[],"lstSanciones":[{}]}""")]
    [InlineData("""{"lstDetalleCabecera":[{}]}""")]
    [InlineData("""{"lstDetalleCabecera":[{"num_SANCIONES":"?","num_DENUNCIAS":0}]}""")]
    [InlineData("""{"lstDetalleCabecera":[{"num_SANCIONES":0.5,"num_DENUNCIAS":0}]}""")]
    public void malformed_replies_are_not_clean_results(string json)
    {
        var error = Assert.Throws<SourceException>(() => Read(json));
        Assert.Equal(SearchErrorCodes.ParseError, error.ErrorCode);
    }

    [Theory]
    [InlineData("""{"lstDetalleCabecera":[],"error":"Unavailable"}""")]
    [InlineData("""{"lstDetalleCabecera":[],"success":false}""")]
    public void a_provider_error_takes_precedence_over_an_empty_list(string json)
    {
        var error = Assert.Throws<SourceException>(() => Read(json));
        Assert.Equal(SearchErrorCodes.SourceUnavailable, error.ErrorCode);
    }

    [Fact]
    public void an_empty_header_array_is_a_valid_empty_result()
    {
        Assert.False(Read("""{"lstDetalleCabecera":[]}""").HasMatches);
    }

    [Theory]
    [InlineData("""{"lstDetalleCabecera":[{"num_SANCIONES":102,"num_DENUNCIAS":0}]}""")]
    [InlineData("""{"lstDetalleCabecera":[{"num_SANCIONES":"102","num_DENUNCIAS":"0"}]}""")]
    public void counts_can_be_numbers_or_strings(string json)
    {
        Assert.Equal(Severities.Medium, Assert.Single(Read(json).Findings).Severity);
    }

    [Fact]
    public void fines_require_an_amount_and_preserve_fractional_values()
    {
        Assert.Throws<SourceException>(() => Read("""{"lstDetalleCabecera":[{}]}""", true));
        Assert.True(Read("""{"lstDetalleCabecera":[{"num_MULTAS":0.25}]}""", true).HasMatches);
    }

    private static SourceScrapeResult Read(string json, bool fines = false)
    {
        using var data = JsonDocument.Parse(json);
        var scraper = new IndecopiScraper(fines ? IndecopiScraper.FinesCode : IndecopiScraper.ComplaintsCode, null!, TimeProvider.System);
        return scraper.Build(data.RootElement, "00000000", 20, DateTimeOffset.UnixEpoch);
    }
}
