using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using Radar.Contracts;

namespace Radar.Sources.Sanctions;

/// <summary>SMV – Sanctions imposed by supervised entity: companies the SMV sanctioned since 2008, read from the public ASP.NET page.</summary>
/// <remarks>Settings: <c>pageUrl</c>, <c>since</c> (dd/MM/yyyy). The page needs a session cookie and its own view state, so a dedicated client is used.</remarks>
public sealed partial class SmvScraper(IHttpClientFactory httpClientFactory, TimeProvider timeProvider, ILogger<SmvScraper> logger)
    : SanctionsListScraper(Code, "SMV – Sanctions imposed by supervised entity", httpClientFactory, timeProvider, logger)
{
    public const string Code = "SMV";
    public const string DefaultUrl = "https://www.smv.gob.pe/ServicioSancionesImpuestas/frm_SancionesEmpresas?data=6D9FF7643381613ADE8EEBB66B8E0CF2C6CC64BCC4";

    protected override async Task<SanctionsList> LoadAsync(HttpClient client, SourceSettings settings, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(settings);
        var url = settings.GetString("pageUrl", DefaultUrl);
        var since = settings.GetString("since", "01/01/2008");

        using var handler = new HttpClientHandler { UseCookies = true, CookieContainer = new System.Net.CookieContainer() };
        using var session = new HttpClient(handler, disposeHandler: false) { Timeout = client.Timeout };
        session.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0");

        var page = await SourceHttp.GetTextAsync(session, new Uri(url), ListName, cancellationToken);
        var form = HiddenFields(page.Content);
        form["ctl00$MainContent$rbTipo"] = "  Persona Jurídica";
        form["ctl00$MainContent$TextBox1"] = "TODOS";
        form["ctl00$MainContent$txtFechDesde"] = since;
        form["ctl00$MainContent$txtFechHasta"] = TimeProvider.GetUtcNow().ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
        form["ctl00$MainContent$cbBuscar"] = "Buscar";

        using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = new FormUrlEncodedContent(form) };
        var html = await SourceHttp.SendTextAsync(session, request, ListName, cancellationToken);
        return BuildList(url, TimeProvider.GetUtcNow(), Parse(() => ParseRows(html, url)));
    }

    internal static Dictionary<string, string> HiddenFields(string html)
    {
        var fields = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (Match match in HiddenRegex().Matches(html))
        {
            fields[match.Groups[1].Value] = WebUtility.HtmlDecode(match.Groups[2].Value);
        }

        return fields;
    }

    internal static List<SanctionsEntry> ParseRows(string html, string detailsUrl)
    {
        var entries = new List<SanctionsEntry>();
        foreach (Match match in RowRegex().Matches(html))
        {
            var name = WebUtility.HtmlDecode(match.Groups[1].Value).Trim();
            if (name.Length == 0 || !int.TryParse(match.Groups[2].Value, out var count))
            {
                continue;
            }

            entries.Add(new SanctionsEntry
            {
                ListCode = Code,
                EntryId = (entries.Count + 1).ToString(CultureInfo.InvariantCulture),
                PrimaryName = name,
                Kind = SanctionsEntryKind.Entity,
                Programs = [count == 1 ? "1 sanction imposed by the SMV" : $"{count} sanctions imposed by the SMV"],
                DetailsUrl = detailsUrl,
            });
        }

        return entries;
    }

    [GeneratedRegex("""<input type="hidden" name="([^"]+)" id="[^"]*" value="([^"]*)"\s*/?>""")]
    private static partial Regex HiddenRegex();

    [GeneratedRegex("""<td style="width:50%;">([^<]*)</td><td align="center" style="width:10%;">(\d+)</td>""")]
    private static partial Regex RowRegex();
}
