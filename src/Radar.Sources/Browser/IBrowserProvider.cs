using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Playwright;
using Radar.Contracts;

namespace Radar.Sources.Browser;

/// <summary>Opens one browser for the whole worker (lazily, and again if it closes) and gives a clean context to each search.</summary>
public interface IBrowserProvider
{
    Task<IBrowserContext> NewContextAsync(CancellationToken cancellationToken);

    /// <summary>
    /// A context of a visible (non-headless) browser, for sites whose firewall rejects headless Chromium (state.gov, dea.gov, SUNAT).
    /// Linux containers run it under a virtual display (Xvfb).
    /// </summary>
    Task<IBrowserContext> NewHeadedContextAsync(CancellationToken cancellationToken);
}
