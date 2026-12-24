namespace Radar.Sources.Browser;

/// <summary>Browser of the sources that need one (section <c>Radar:Browser</c>).</summary>
public sealed class BrowserOptions
{
    public const string SectionName = "Radar:Browser";

    /// <summary>
    /// Installed browser to use: <c>msedge</c> (default, already present on Windows) or <c>chrome</c>.
    /// Empty uses the Chromium that <c>playwright install chromium</c> downloads (the option for Linux containers).
    /// </summary>
    public string? Channel { get; set; } = "msedge";

    public bool Headless { get; set; } = true;

    /// <summary>Path of a browser executable; overrides <see cref="Channel"/>.</summary>
    public string? ExecutablePath { get; set; }

    public string Locale { get; set; } = "es-PE";

    public string TimezoneId { get; set; } = "America/Lima";

    /// <summary>
    /// User agent of the pages. Empty keeps the one of the browser; in headless mode without its <c>HeadlessChrome</c> mark,
    /// which the firewall of SUNAT rejects.
    /// </summary>
    public string? UserAgent { get; set; }

    /// <summary>
    /// Extra Chromium command-line flags. The worker image sets <c>--disable-dev-shm-usage</c> because the deployment
    /// gives the container Docker's default 64 MB <c>/dev/shm</c>.
    /// </summary>
    public string[] Args { get; set; } = [];
}
