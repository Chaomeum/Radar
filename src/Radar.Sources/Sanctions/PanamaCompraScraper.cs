using System.Text.Json;
using Microsoft.Extensions.Logging;
using Radar.Contracts;

namespace Radar.Sources.Sanctions;

/// <summary>Panama Compra registers of fined and disabled contractors, read from the public service the PanamaCompra portal itself uses.</summary>
/// <remarks>Settings: <c>listUrl</c>, besides those of <see cref="SanctionsListScraper"/>. One instance per register (fined and disabled).</remarks>
public sealed class PanamaCompraScraper(
    string code,
    string listName,
    string defaultListUrl,
    IHttpClientFactory httpClientFactory,
    TimeProvider timeProvider,
    ILogger logger)
    : SanctionsListScraper(code, listName, httpClientFactory, timeProvider, logger)
{
    public const string PortalUrl = "https://www.panamacompra.gob.pa/Inicio/";
    public const string DefaultFinedUrl = "https://www.panamacompra.gob.pa/Security/AmbientePublico.asmx/ProveedoresMultados";
    public const string DefaultDisabledUrl = "https://www.panamacompra.gob.pa/Security/AmbientePublico.asmx/proveedoresInhabilitados";

    protected override async Task<SanctionsList> LoadAsync(HttpClient client, SourceSettings settings, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);

        using var request = new HttpRequestMessage(HttpMethod.Post, settings.GetString("listUrl", defaultListUrl))
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string> { ["METHOD"] = "0", ["VALUE"] = "{}" }),
        };
        var json = await SourceHttp.SendTextAsync(client, request, ListName, cancellationToken);
        var entries = Parse(() => ParseEntries(json, SourceCode));
        return BuildList(PortalUrl, null, entries);
    }

    /// <summary>Parses the response of the register service into list entries.</summary>
    public static IReadOnlyCollection<SanctionsEntry> ParseEntries(string json, string listCode)
    {
        ArgumentNullException.ThrowIfNull(json);

        using var document = JsonDocument.Parse(json);
        var entries = new List<SanctionsEntry>();
        if (document.RootElement.TryGetProperty("listNews", out var rows) && rows.ValueKind == JsonValueKind.Array)
        {
            foreach (var row in rows.EnumerateArray())
            {
                var trade = Text(row, "nameComercial");
                var legal = Text(row, "razonSocial");
                var primary = trade ?? legal;
                if (primary is null)
                {
                    continue;
                }

                var representative = Text(row, "representanteLegal");
                var remarks = string.Join(" | ", new[] { Text(row, "institution"), Text(row, "title"), Text(row, "date"), representative is null ? null : $"Legal representative: {representative}" }.Where(part => part is not null));
                entries.Add(new SanctionsEntry
                {
                    ListCode = listCode,
                    EntryId = $"{listCode}-{entries.Count + 1}",
                    PrimaryName = primary,
                    Kind = SanctionsEntryKind.Entity,
                    Aliases = legal is not null && !string.Equals(legal, primary, StringComparison.OrdinalIgnoreCase) ? [legal] : [],
                    Remarks = remarks.Length == 0 ? null : remarks,
                    Nationalities = ["PA"],
                    DetailsUrl = PortalUrl,
                });
            }
        }

        return entries.Count == 0
            ? throw new SourceException(SearchErrorCodes.ParseError, "The Panamá Compra register arrived empty or in an unknown format.", retryable: true)
            : entries;
    }

    private static string? Text(JsonElement row, string property) =>
        row.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(value.GetString())
            ? value.GetString()!.Trim()
            : null;
}
