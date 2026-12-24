using System.Runtime.CompilerServices;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Playwright;
using Radar.Contracts;
using Radar.Sources.Browser;

namespace Radar.Sources.Peru;

/// <summary>
/// SUNAT RUC lookup. The site is behind a WAF that rejects plain HTTP clients, so it is read with a real, headed browser.
/// Only companies with a valid RUC are searched; the API marks the others as Skipped before they get here.
/// </summary>
/// <remarks>Settings: <c>baseUrl</c> and <c>searchPath</c>.</remarks>
public sealed partial class SunatScraper(IBrowserProvider browserProvider, TimeProvider timeProvider, ILogger<SunatScraper> logger) : ISourceScraper
{
    public const string Code = "SUNAT";
    public const string DefaultBaseUrl = "https://e-consultaruc.sunat.gob.pe";
    public const string DefaultSearchPath = "/cl-ti-itmrconsruc/FrameCriterioBusquedaWeb.jsp";

    private const string WaitForResultScript = """
        () => {
          const headings = [...document.querySelectorAll('.list-group-item-heading')];
          if (headings.some(h => /n[uú]mero de ruc/i.test(h.textContent || ''))) return 'result';
          const text = ((document.body && document.body.innerText) || '').toLowerCase();
          if (/request rejected|url was rejected|access denied/.test(text)) return 'rejected';
          if (/no existe|no se encontr|no es v[aá]lido|no registrado|no corresponde/.test(text)) return 'notfound';
          if (document.querySelector('#txtCodigo, img[src*="captcha" i], .g-recaptcha, iframe[src*="recaptcha"]')) return 'captcha';
          return false;
        }
        """;

    private const string ReadFieldsScript = """
        () => {
          const fields = [];
          let current = null;
          const nodes = document.querySelectorAll('.list-group-item .list-group-item-heading, .list-group-item .list-group-item-text, .list-group-item tr');
          for (const node of nodes) {
            if (node.tagName !== 'TR' && node.closest('tr')) continue;
            const text = (node.innerText || node.textContent || '').replace(/\s+/g, ' ').trim();
            if (!text) continue;
            if (node.matches('.list-group-item-heading') && text.endsWith(':')) {
              current = { label: text, values: [] };
              fields.push(current);
            } else if (current) {
              current.values.push(text);
            }
          }
          return JSON.stringify(fields);
        }
        """;

    public string SourceCode => Code;

    public async Task<SourceScrapeResult> SearchAsync(SourceQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        var ruc = TaxIds.Normalize(query.Subject.TaxId);
        if (ruc is null)
        {
            throw new SourceException(SearchErrorCodes.MissingTaxId, "SUNAT searches by RUC and the request does not carry one.", retryable: false);
        }

        if (!TaxIds.IsValidPeruRuc(ruc))
        {
            throw new SourceException(SearchErrorCodes.InvalidTaxId, $"'{ruc}' is not a valid RUC (11 digits and a check digit).", retryable: false);
        }

        var url = query.Settings.GetString("baseUrl", DefaultBaseUrl).TrimEnd('/') + query.Settings.GetString("searchPath", DefaultSearchPath);
        var timeout = Math.Max(10, query.Source.TimeoutSeconds - 5) * 1000f;

        // From the Azure worker host Cloudflare answers the RUC POST of headless Chromium with a security check that never
        // clears, while a headed browser (Xvfb in the container) gets the result: verified on QA, December 2026.
        var context = await browserProvider.NewHeadedContextAsync(cancellationToken);
        var stage = new StrongBox<string>("opening the browser");
        await using (context)
        {
            using var abort = cancellationToken.Register(() => _ = context.CloseAsync());
            try
            {
                return await SearchAsync(context, url, ruc, timeout, stage);
            }
            catch (Exception exception) when (cancellationToken.IsCancellationRequested && exception is PlaywrightException or TimeoutException)
            {
                throw new OperationCanceledException("The SUNAT search was cancelled.", exception, cancellationToken);
            }
            catch (TimeoutException exception)
            {
                throw new SourceException(SearchErrorCodes.Timeout, $"SUNAT did not respond in {timeout / 1000:0} s while {stage.Value}.", retryable: true, exception);
            }
            catch (PlaywrightException exception)
            {
                throw new SourceException(SearchErrorCodes.SourceUnavailable, $"The browser could not complete the SUNAT query: {exception.Message}", retryable: true, exception);
            }
        }
    }

    private static SourceException AntiBot() =>
        new(SearchErrorCodes.AntiBotChallenge, "The SUNAT firewall rejected the query (Request Rejected).", retryable: true);

    /// <summary>Whether the page is the Cloudflare security check ("Just a moment…") that SUNAT shows instead of the form or the result.</summary>
    internal static bool IsSecurityCheck(string title, string text) =>
        SecurityCheckText().IsMatch(title) || SecurityCheckText().IsMatch(text);

    private async Task<SourceScrapeResult> SearchAsync(IBrowserContext context, string url, string ruc, float timeout, StrongBox<string> stage)
    {
        stage.Value = "opening the browser page";
        var page = await context.NewPageAsync();
        page.SetDefaultTimeout(timeout);
        try
        {
            return await SearchAsync(page, url, ruc, timeout, stage);
        }
        catch (TimeoutException) when (!page.IsClosed)
        {
            if (await ShowsSecurityCheckAsync(page))
            {
                throw new SourceException(
                    SearchErrorCodes.AntiBotChallenge,
                    $"SUNAT kept showing the Cloudflare security check for {timeout / 1000:0} s while {stage.Value}.",
                    retryable: true);
            }

            throw;
        }
    }

    private async Task<SourceScrapeResult> SearchAsync(IPage page, string url, string ruc, float timeout, StrongBox<string> stage)
    {
        var dialog = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        page.Dialog += async (_, alert) =>
        {
            dialog.TrySetResult(alert.Message);
            try
            {
                await alert.AcceptAsync();
            }
            catch (PlaywrightException)
            {
                // The page was closed before the dialog could be accepted.
            }
        };

        stage.Value = "loading the search form";
        var response = await page.GotoAsync(url, new PageGotoOptions { WaitUntil = WaitUntilState.DOMContentLoaded });
        if (response is { Status: 403 } || await IsRejectedAsync(page))
        {
            throw AntiBot();
        }

        stage.Value = "submitting the RUC";
        await page.FillAsync("#txtRuc", ruc);
        await page.ClickAsync("#btnAceptar");

        stage.Value = "waiting for the result";
        var outcome = page.WaitForFunctionAsync(WaitForResultScript, null, new PageWaitForFunctionOptions { PollingInterval = 250, Timeout = timeout });
        _ = outcome.ContinueWith(static task => task.Exception, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
        var first = await Task.WhenAny(outcome, dialog.Task);
        var retrievedAt = timeProvider.GetUtcNow();

        if (first == dialog.Task)
        {
            var message = await dialog.Task;
            LogDialog(logger, ruc, message);
            if (!NotFoundText().IsMatch(message))
            {
                throw new SourceException(SearchErrorCodes.SourceUnavailable, $"SUNAT showed an unexpected message: {message}", retryable: true);
            }

            return NotFound(ruc, url, retrievedAt, message, await CaptureAsync(page));
        }

        var state = await (await outcome).JsonValueAsync<string>();
        switch (state)
        {
            case "rejected":
                throw AntiBot();
            case "captcha":
                throw new SourceException(SearchErrorCodes.CaptchaRequired, "SUNAT asked for a captcha.", retryable: true);
            case "notfound":
                return NotFound(ruc, url, retrievedAt, "SUNAT has no record of the RUC queried.", await CaptureAsync(page));
        }

        var json = await page.EvaluateAsync<string>(ReadFieldsScript);
        var fields = JsonSerializer.Deserialize<List<SunatField>>(json, ContractJson.Options) ?? [];
        var payload = SunatResultMapper.Map(ruc, fields, page.Url, retrievedAt);
        if (payload.LegalName is null && payload.Status is null)
        {
            throw new SourceException(SearchErrorCodes.ParseError, "The SUNAT page changed: the RUC fields were not found.", retryable: false);
        }

        var finding = SunatResultMapper.ToFinding(payload);
        return new SourceScrapeResult
        {
            HasMatches = true,
            MatchCount = 1,
            Summary = $"{payload.LegalName ?? ruc} (RUC {payload.Ruc}): {finding.Description}. {payload.Activities.Count} economic activity(ies).",
            PayloadSchemaVersion = SunatPayload.SchemaVersion,
            Payload = SourceScrapeResult.ToPayload(payload),
            Findings = [finding],
            Evidences = await CaptureAsync(page),
        };
    }

    private static async Task<bool> IsRejectedAsync(IPage page)
    {
        var text = await page.EvaluateAsync<string>("() => (document.body && document.body.innerText) || ''");
        return text.Contains("Request Rejected", StringComparison.OrdinalIgnoreCase) || text.Contains("URL was rejected", StringComparison.OrdinalIgnoreCase);
    }

    private static async Task<bool> ShowsSecurityCheckAsync(IPage page)
    {
        try
        {
            var text = await page.EvaluateAsync<string>("() => (document.body && document.body.innerText) || ''");
            return IsSecurityCheck(await page.TitleAsync(), text);
        }
        catch (PlaywrightException)
        {
            return false;
        }
    }

    private static async Task<IReadOnlyList<CapturedEvidence>> CaptureAsync(IPage page)
    {
        var screenshot = await page.ScreenshotAsync(new PageScreenshotOptions { FullPage = true, Type = ScreenshotType.Png });
        var html = await page.ContentAsync();
        return
        [
            new CapturedEvidence(EvidenceKinds.Screenshot, screenshot, page.Url),
            new CapturedEvidence(EvidenceKinds.Html, System.Text.Encoding.UTF8.GetBytes(html), page.Url),
        ];
    }

    private static SourceScrapeResult NotFound(string ruc, string url, DateTimeOffset retrievedAt, string message, IReadOnlyList<CapturedEvidence> evidences) => new()
    {
        HasMatches = false,
        MatchCount = 0,
        Summary = $"RUC {ruc}: {message}",
        PayloadSchemaVersion = SunatPayload.SchemaVersion,
        Payload = SourceScrapeResult.ToPayload(new SunatPayload
        {
            Found = false,
            Ruc = ruc,
            OtherFields = new Dictionary<string, string> { ["Message"] = message },
            SourceUrl = url,
            RetrievedAt = retrievedAt,
        }),
        Evidences = evidences,
    };

    [LoggerMessage(Level = LogLevel.Information, Message = "SUNAT showed a dialog for RUC {Ruc}: {Message}")]
    private static partial void LogDialog(ILogger logger, string ruc, string message);

    [System.Text.RegularExpressions.GeneratedRegex("no existe|no se encontr|no es v[aá]lido|no registrado|no corresponde", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex NotFoundText();

    [System.Text.RegularExpressions.GeneratedRegex("^(just a moment|un momento)|security verification|verificaci[oó]n de seguridad", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex SecurityCheckText();
}
