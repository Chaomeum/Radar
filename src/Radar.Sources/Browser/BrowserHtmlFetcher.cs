using Microsoft.Playwright;
using Radar.Contracts;

namespace Radar.Sources.Browser;

/// <summary>Loads a page with a real browser and returns its HTML, with the browser failures translated to <see cref="SearchErrorCodes"/>.</summary>
public static class BrowserHtmlFetcher
{
    /// <summary>Opens <paramref name="url"/> (headed or headless) and returns the HTML once the page, and the optional <paramref name="interact"/> step, finished.</summary>
    /// <param name="browserProvider">Source of the browser contexts.</param>
    /// <param name="url">Page to open.</param>
    /// <param name="sourceName">Name of the source, for the error messages.</param>
    /// <param name="headed">Whether the site rejects headless Chromium and needs a visible browser.</param>
    /// <param name="timeoutSeconds">Time given to the whole page load.</param>
    /// <param name="interact">Optional step on the loaded page (fill a form, wait for results); its result replaces the page HTML.</param>
    /// <param name="cancellationToken">Cancellation of the search.</param>
    public static async Task<string> GetHtmlAsync(
        IBrowserProvider browserProvider,
        Uri url,
        string sourceName,
        bool headed,
        int timeoutSeconds,
        Func<IPage, Task>? interact,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(browserProvider);
        ArgumentNullException.ThrowIfNull(url);

        var timeout = Math.Max(10, timeoutSeconds - 5) * 1000f;
        var context = headed
            ? await browserProvider.NewHeadedContextAsync(cancellationToken)
            : await browserProvider.NewContextAsync(cancellationToken);
        await using (context)
        {
            using var abort = cancellationToken.Register(() => _ = context.CloseAsync());
            try
            {
                var page = await context.NewPageAsync();
                page.SetDefaultTimeout(timeout);
                var response = await page.GotoAsync(url.ToString(), new PageGotoOptions { WaitUntil = WaitUntilState.DOMContentLoaded });
                if (response is { Status: 403 })
                {
                    throw new SourceException(SearchErrorCodes.AntiBotChallenge, $"{sourceName} rejected the browser (HTTP {response.Status}).", retryable: true)
                    {
                        HttpStatus = response.Status,
                        Host = url.Host.ToLowerInvariant(),
                        Fault = SourceFaultClassifier.FromHttpStatus(response.Status),
                    };
                }

                if (response is { Status: 429 })
                {
                    throw new SourceException(SearchErrorCodes.RateLimited, $"{sourceName} rate limited the browser (HTTP 429).", retryable: true)
                    {
                        RetryAfter = SourceHttp.RetryAfterOf(response.Headers.GetValueOrDefault("retry-after"), null),
                        HttpStatus = response.Status,
                        Host = url.Host.ToLowerInvariant(),
                        Fault = SourceFaultClassifier.FromHttpStatus(response.Status),
                    };
                }

                if (interact is not null)
                {
                    await interact(page);
                }

                return await page.ContentAsync();
            }
            catch (Exception exception) when (cancellationToken.IsCancellationRequested && exception is PlaywrightException or TimeoutException)
            {
                throw new OperationCanceledException($"The {sourceName} search was cancelled.", exception, cancellationToken);
            }
            catch (TimeoutException exception)
            {
                throw new SourceException(SearchErrorCodes.Timeout, $"{sourceName} did not respond in {timeout / 1000:0} s.", retryable: true, exception)
                {
                    Fault = new SourceFault(SourceFaultKinds.Unknown, SourceCallPhases.Request, nameof(TimeoutException)),
                };
            }
            catch (PlaywrightException exception)
            {
                throw new SourceException(SearchErrorCodes.SourceUnavailable, $"The browser could not load {sourceName}: {exception.Message}", retryable: true, exception)
                {
                    Host = url.Host.ToLowerInvariant(),
                    Fault = SourceFaultClassifier.FromBrowserError(exception.Message) ?? new SourceFault(SourceFaultKinds.Unknown, null, nameof(PlaywrightException)),
                };
            }
        }
    }
}
