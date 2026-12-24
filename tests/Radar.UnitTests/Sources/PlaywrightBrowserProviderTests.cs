using Radar.Sources.Browser;

namespace Radar.UnitTests.Sources;

public sealed class PlaywrightBrowserProviderTests
{
    [Fact]
    public void the_configured_chromium_flags_follow_the_automation_flag()
    {
        var options = new BrowserOptions { Args = ["--disable-dev-shm-usage"] };

        Assert.Equal(
            ["--disable-blink-features=AutomationControlled", "--disable-dev-shm-usage"],
            PlaywrightBrowserProvider.LaunchArgs(options));
    }

    [Fact]
    public void without_configured_flags_only_the_automation_flag_is_used()
    {
        Assert.Equal(["--disable-blink-features=AutomationControlled"], PlaywrightBrowserProvider.LaunchArgs(new BrowserOptions()));
    }
}
