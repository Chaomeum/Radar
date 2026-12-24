using Radar.Api.Email;

namespace Radar.UnitTests.Email;

/// <summary>Covers the diagnosis of the email configuration.</summary>
public sealed class EmailOptionsTests
{
    [Fact]
    public void by_default_it_is_off_and_names_what_is_missing()
    {
        var status = new EmailOptions().Describe();

        Assert.Equal(EmailConfigurationIssue.NotEnabled, status.Issue);
        Assert.Equal(["Radar__Email__Enabled", "Radar__Email__FromAddress"], status.MissingSettings);
    }

    [Fact]
    public void sendgrid_needs_a_sender_and_a_key()
    {
        var options = new EmailOptions { Enabled = true, Provider = "SendGrid", PortalBaseUrl = "https://portal.example.test/radar" };
        Assert.Equal(EmailConfigurationIssue.MissingFromAddress, options.Describe().Issue);

        options.FromAddress = "radar@example.test";
        var status = options.Describe();
        Assert.Equal(EmailConfigurationIssue.MissingApiKey, status.Issue);
        Assert.Equal(["Radar__Email__SendGridApiKey"], status.MissingSettings);
        Assert.False(options.IsConfigured);

        options.SendGridApiKey = "key";
        Assert.Equal(EmailConfigurationIssue.Ready, options.Describe().Issue);
        Assert.True(options.IsConfigured);
    }

    [Theory]
    [InlineData("http://localhost:4300")]
    [InlineData("https://localhost/radar")]
    [InlineData("https://127.0.0.1")]
    [InlineData("http://portal.example.test")]
    [InlineData("/radar")]
    [InlineData("")]
    public void sendgrid_needs_the_public_https_url_of_the_portal_for_the_links(string portalBaseUrl)
    {
        var options = new EmailOptions { Enabled = true, Provider = "SendGrid", FromAddress = "radar@example.test", SendGridApiKey = "key", PortalBaseUrl = portalBaseUrl };

        var status = options.Describe();

        Assert.Equal(EmailConfigurationIssue.MissingPortalBaseUrl, status.Issue);
        Assert.Equal(["Radar__Email__PortalBaseUrl"], status.MissingSettings);
        Assert.False(options.IsConfigured);
    }

    [Fact]
    public void the_file_provider_keeps_working_with_the_local_portal()
    {
        var options = new EmailOptions { Enabled = true, FromAddress = "radar@example.test", PortalBaseUrl = "http://localhost:4300" };

        Assert.Equal(EmailConfigurationIssue.FileProvider, options.Describe().Issue);
        Assert.True(options.IsConfigured);
    }

    [Fact]
    public void the_file_provider_is_flagged_because_it_sends_nothing()
    {
        var status = new EmailOptions { Enabled = true, FromAddress = "radar@example.test" }.Describe();

        Assert.Equal(EmailConfigurationIssue.FileProvider, status.Issue);
        Assert.Empty(status.MissingSettings);
    }

    [Fact]
    public void an_unknown_provider_is_reported()
    {
        var status = new EmailOptions { Enabled = true, Provider = "Smtp", FromAddress = "radar@example.test" }.Describe();

        Assert.Equal(EmailConfigurationIssue.UnknownProvider, status.Issue);
        Assert.Equal(["Radar__Email__Provider"], status.MissingSettings);
    }
}
