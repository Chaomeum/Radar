using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Playwright;
using Radar.Contracts;

namespace Radar.Sources.Browser;

/// <inheritdoc cref="IBrowserProvider"/>
public sealed partial class PlaywrightBrowserProvider(IOptions<BrowserOptions> options, ILogger<PlaywrightBrowserProvider> logger)
    : IBrowserProvider, IAsyncDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private IPlaywright? _playwright;
    private BrowserSession? _session;
    private BrowserSession? _headedSession;

    public Task<IBrowserContext> NewContextAsync(CancellationToken cancellationToken) => OpenContextAsync(headed: false, cancellationToken);

    public Task<IBrowserContext> NewHeadedContextAsync(CancellationToken cancellationToken) => OpenContextAsync(headed: true, cancellationToken);

    private async Task<IBrowserContext> OpenContextAsync(bool headed, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        var session = await GetSessionAsync(settings, headed, cancellationToken);
        return await session.Browser.NewContextAsync(new BrowserNewContextOptions
        {
            Locale = settings.Locale,
            TimezoneId = settings.TimezoneId,
            UserAgent = session.UserAgent,
            ViewportSize = new ViewportSize { Width = 1366, Height = 900 },
        });
    }

    public async ValueTask DisposeAsync()
    {
        if (_session is not null)
        {
            await _session.Browser.DisposeAsync();
        }

        if (_headedSession is not null)
        {
            await _headedSession.Browser.DisposeAsync();
        }

        _playwright?.Dispose();
        _gate.Dispose();
    }

    /// <summary>
    /// Headless Chromium announces itself as <c>HeadlessChrome</c> in the user agent, and firewalls such as the one of SUNAT
    /// reject it with a 403; the rest of the user agent is the one of the installed browser.
    /// </summary>
    internal static string WithoutHeadlessMarker(string userAgent) =>
        userAgent
            .Replace("HeadlessChrome/", "Chrome/", StringComparison.Ordinal)
            .Replace("HeadlessEdg/", "Edg/", StringComparison.Ordinal);

    internal static string[] LaunchArgs(BrowserOptions settings) =>
        ["--disable-blink-features=AutomationControlled", .. settings.Args];

    private async Task<BrowserSession> GetSessionAsync(BrowserOptions settings, bool headed, CancellationToken cancellationToken)
    {
        if ((headed ? _headedSession : _session) is { Browser.IsConnected: true } current)
        {
            return current;
        }

        await _gate.WaitAsync(cancellationToken);
        try
        {
            if ((headed ? _headedSession : _session) is { Browser.IsConnected: true } opened)
            {
                return opened;
            }

            if ((headed ? _headedSession : _session) is { } stale)
            {
                await stale.Browser.DisposeAsync();
            }

            var headless = settings.Headless && !headed;

            var channel = string.IsNullOrWhiteSpace(settings.ExecutablePath) && !string.IsNullOrWhiteSpace(settings.Channel) ? settings.Channel : null;
            IBrowser? browser = null;
            try
            {
                _playwright ??= await Playwright.CreateAsync();
                browser = await _playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions
                {
                    Headless = headless,
                    Channel = channel,
                    ExecutablePath = string.IsNullOrWhiteSpace(settings.ExecutablePath) ? null : settings.ExecutablePath,
                    Args = LaunchArgs(settings),
                });
                var userAgent = !string.IsNullOrWhiteSpace(settings.UserAgent) ? settings.UserAgent
                    : headless ? WithoutHeadlessMarker(await ReadUserAgentAsync(browser))
                    : null;
                var created = new BrowserSession(browser, userAgent);
                if (headed)
                {
                    _headedSession = created;
                }
                else
                {
                    _session = created;
                }
            }
            catch (PlaywrightException exception)
            {
                if (browser is not null)
                {
                    await browser.DisposeAsync();
                }

                throw new SourceException(
                    SearchErrorCodes.WorkerError,
                    $"Could not open the browser ({channel ?? settings.ExecutablePath ?? "chromium"}): {exception.Message}",
                    retryable: false,
                    exception);
            }

            LogBrowserStarted(logger, channel ?? settings.ExecutablePath ?? "chromium", headless, (headed ? _headedSession : _session)!.Browser.Version);
            return (headed ? _headedSession : _session)!;
        }
        finally
        {
            _gate.Release();
        }
    }

    private static async Task<string> ReadUserAgentAsync(IBrowser browser)
    {
        var context = await browser.NewContextAsync();
        await using (context)
        {
            var page = await context.NewPageAsync();
            return await page.EvaluateAsync<string>("() => navigator.userAgent");
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Browser {Browser} started (headless: {Headless}, version {Version})")]
    private static partial void LogBrowserStarted(ILogger logger, string browser, bool headless, string version);

    /// <summary>The open browser and the user agent of its contexts (null keeps the one of the browser).</summary>
    private sealed record BrowserSession(IBrowser Browser, string? UserAgent);
}
