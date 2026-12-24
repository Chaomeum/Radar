using System.Globalization;
using Radar.Api.Email;

namespace Radar.UnitTests.Email;

/// <summary>Covers the content of the first sign-in email.</summary>
public sealed class UserFirstSignedInEmailTemplateTests
{
    [Fact]
    public void the_email_states_the_time_warns_about_misuse_and_links_only_to_the_portal()
    {
        var at = DateTimeOffset.Parse("2026-12-01T10:05:00Z", CultureInfo.InvariantCulture);

        var content = new UserFirstSignedInEmailTemplate().Build(new UserFirstSignedIn(Guid.NewGuid(), "ana@example.test", "<i>Ana</i>", "Admin", at), "https://portal.example.test/radar");

        Assert.Contains("01/12/2026 10:05 (UTC)", content.Text, StringComparison.Ordinal);
        Assert.Contains("avise de inmediato", content.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("<i>Ana</i>", content.Html, StringComparison.Ordinal);
        var links = System.Text.RegularExpressions.Regex.Matches(content.Html, "href=\"([^\"]+)\"").Select(match => match.Groups[1].Value);
        Assert.All(links, link => Assert.Equal("https://portal.example.test/radar/", link));
    }
}
