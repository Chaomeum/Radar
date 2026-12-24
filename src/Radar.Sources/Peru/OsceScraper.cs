using System.Globalization;
using System.Text.Json;
using Radar.Contracts;

namespace Radar.Sources.Peru;

/// <summary>Live lookup by RUC against the public JSON API behind OSCE's State supplier search. No captcha involved.</summary>
/// <remarks>Settings: <c>baseUrl</c> and <c>maxContracts</c> (20).</remarks>
public sealed class OsceScraper(OsceView view, IHttpClientFactory httpClientFactory, TimeProvider timeProvider) : ISourceScraper
{
    public const string ProfileCode = "OSCEPROV";
    public const string ContractsCode = "OSCECONTR";
    public const string DefaultBaseUrl = "https://eap.osce.gob.pe/perfilprov-bus/1.0/ficha";
    private const string DetailsUrl = "https://apps.osce.gob.pe/perfilprov-ui/buscar";

    public string SourceCode => view == OsceView.Profile ? ProfileCode : ContractsCode;

    private string ListName => view == OsceView.Profile ? "OSCE – State suppliers" : "OSCE – State contracts";

    public async Task<SourceScrapeResult> SearchAsync(SourceQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var ruc = TaxIds.Normalize(query.Subject.TaxId);
        if (ruc is null)
        {
            throw new SourceException(SearchErrorCodes.MissingTaxId, "OSCE searches by RUC and the request does not carry one.", retryable: false);
        }

        if (!TaxIds.IsValidPeruRuc(ruc))
        {
            throw new SourceException(SearchErrorCodes.InvalidTaxId, $"'{ruc}' is not a valid RUC (11 digits and a check digit).", retryable: false);
        }

        var baseUrl = query.Settings.GetString("baseUrl", DefaultBaseUrl).TrimEnd('/');
        var client = httpClientFactory.CreateClient(SourceHttp.ClientName);
        var retrievedAt = timeProvider.GetUtcNow();
        return view == OsceView.Profile
            ? await ProfileAsync(client, baseUrl, ruc, retrievedAt, cancellationToken)
            : await ContractsAsync(client, baseUrl, ruc, Math.Clamp(query.Settings.GetInt("maxContracts", 20), 1, 100), retrievedAt, cancellationToken);
    }

    private async Task<SourceScrapeResult> ProfileAsync(HttpClient client, string baseUrl, string ruc, DateTimeOffset retrievedAt, CancellationToken cancellationToken)
    {
        using var document = await GetAsync(client, new Uri($"{baseUrl}/{ruc}"), cancellationToken);
        var root = document.RootElement;
        if (Child(root, "proveedorT01") is not { } provider)
        {
            return Empty(ruc, retrievedAt, $"RUC {ruc} is not registered as a State supplier in OSCE.");
        }

        var name = provider.TextOrNull("nomRzsProv");
        var enabled = Bool(provider, "esHabilitado");
        var fit = Bool(provider, "esAptoContratar");
        var sanctions = new List<string>();
        if (Child(Child(root, "estadisticaT01") ?? default, "seccionSancionF01") is { } section
            && section.TryGetProperty("sancionesT01", out var list) && list.ValueKind == JsonValueKind.Array)
        {
            sanctions.AddRange(list.EnumerateArray().Select(Describe).Where(line => line.Length > 0));
        }

        var findings = new List<FindingMessage>();
        foreach (var sanction in sanctions)
        {
            findings.Add(Finding(FindingTypes.Sanction, Severities.High, name, ruc, $"Sanction by OSCE/Public Procurement Tribunal: {sanction}."));
        }

        if (sanctions.Count == 0 && fit == false)
        {
            findings.Add(Finding(FindingTypes.Sanction, Severities.Medium, name, ruc, "The supplier is listed as not fit to contract with the State."));
        }

        var status = $"{(enabled == true ? "enabled" : "not enabled")}, {(fit == true ? "fit" : "not fit")} to contract";
        var summary = sanctions.Count > 0
            ? $"{name ?? ruc} (RUC {ruc}): {sanctions.Count} sanction(s) in OSCE; {status}."
            : $"{name ?? ruc} (RUC {ruc}): State supplier {status}; no sanctions recorded.";
        var payload = new { found = true, ruc, name, enabled, fitToContract = fit, sanctions, sourceUrl = $"{baseUrl}/{ruc}", retrievedAt };
        return Result(findings, summary, payload, retrievedAt);
    }

    private async Task<SourceScrapeResult> ContractsAsync(HttpClient client, string baseUrl, string ruc, int max, DateTimeOffset retrievedAt, CancellationToken cancellationToken)
    {
        using var document = await GetAsync(client, new Uri($"{baseUrl}/{ruc}/contrataciones/exportar?langTag=es&searchText=&pageSize=500&pageNumber=1"), cancellationToken);
        var root = document.RootElement;
        var total = Child(root, "searchInfo") is { } info && info.TryGetProperty("hitsTotal", out var hits) && hits.TryGetInt32(out var count) ? count : 0;
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("contratosE01", out var rows) || rows.ValueKind != JsonValueKind.Array || rows.GetArrayLength() == 0)
        {
            return Empty(ruc, retrievedAt, $"No State contracts for RUC {ruc} in OSCE.");
        }

        var contracts = rows.EnumerateArray().Select(row => new
        {
            entity = row.TextOrNull("entidad"),
            kind = row.TextOrNull("objeto"),
            description = row.TextOrNull("descripcion"),
            currency = row.TextOrNull("moneda_del_monto_del_contrato_original"),
            amount = Number(row, "monto_del_contrato_original"),
            signedOn = Date(row, "fecha_de_firma_de_contrato"),
            status = row.TextOrNull("estado"),
        }).OrderByDescending(c => c.signedOn).ToList();

        var soles = contracts.Where(c => string.Equals(c.currency, "SOLES", StringComparison.OrdinalIgnoreCase)).Sum(c => c.amount ?? 0);
        var latest = contracts[0];
        var summary = $"RUC {ruc}: {Math.Max(total, contracts.Count)} State contract(s) in OSCE; latest with {latest.entity ?? "an entity"} ({latest.signedOn?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "n/a"}). Total amount in soles: {soles.ToString("N0", CultureInfo.InvariantCulture)}.";
        var finding = new FindingMessage
        {
            FindingType = FindingTypes.PublicContract,
            RiskCategory = "GovernmentPepLinks",
            Severity = Severities.Low,
            ClassifierVersion = "osce-api-v1",
            Relevance = 1m,
            MatchedDocument = ruc,
            Score = 100m,
            Description = summary,
            EventDate = latest.signedOn,
            Amount = soles > 0 ? soles : null,
            Url = DetailsUrl,
        };
        var payload = new { found = true, ruc, totalContracts = Math.Max(total, contracts.Count), totalSoles = soles, contracts = contracts.Take(max), retrievedAt };
        return Result([finding], summary, payload, retrievedAt);
    }

    private FindingMessage Finding(string type, string severity, string? name, string ruc, string description) => new()
    {
        FindingType = type,
        RiskCategory = "SanctionsLists",
        Severity = severity,
        ClassifierVersion = "osce-api-v1",
        Relevance = 1m,
        MatchedName = name,
        MatchedDocument = ruc,
        Score = 100m,
        Description = $"{ListName}: {description}",
        Url = DetailsUrl,
    };

    private static SourceScrapeResult Empty(string ruc, DateTimeOffset retrievedAt, string summary) => new()
    {
        HasMatches = false,
        MatchCount = 0,
        Summary = summary,
        PayloadSchemaVersion = 1,
        Payload = SourceScrapeResult.ToPayload(new { found = false, ruc, retrievedAt }),
    };

    private SourceScrapeResult Result(List<FindingMessage> findings, string summary, object payload, DateTimeOffset retrievedAt)
    {
        var report = new EvidenceReport($"Search record – {ListName}", retrievedAt)
            .Fields("Result", new Dictionary<string, string?> { ["Summary"] = summary, ["Source"] = DetailsUrl })
            .Table("Findings", ["Description"], findings.Select(f => (IReadOnlyList<string?>)[f.Description]), "No findings.");
        return new SourceScrapeResult
        {
            HasMatches = findings.Count > 0,
            MatchCount = findings.Count,
            Summary = summary,
            PayloadSchemaVersion = 1,
            Payload = SourceScrapeResult.ToPayload(payload),
            Findings = findings,
            Evidences = [new CapturedEvidence(EvidenceKinds.Html, report.ToBytes())],
        };
    }

    private async Task<JsonDocument> GetAsync(HttpClient client, Uri uri, CancellationToken cancellationToken)
    {
        var response = await SourceHttp.GetTextAsync(client, uri, ListName, cancellationToken);
        try
        {
            return JsonDocument.Parse(response.Content);
        }
        catch (JsonException exception)
        {
            throw new SourceException(SearchErrorCodes.ParseError, $"OSCE did not respond with valid JSON: {exception.Message}", retryable: true, exception);
        }
    }

    private static string Describe(JsonElement item) => item.ValueKind == JsonValueKind.Object
        ? string.Join("; ", item.EnumerateObject()
            .Where(p => p.Value.ValueKind is JsonValueKind.String or JsonValueKind.Number && !string.IsNullOrWhiteSpace(p.Value.ToString()))
            .Select(p => $"{p.Name}: {p.Value}"))
        : item.ToString();

    /// <summary>The named child when the parent is an object and the child is an object too; OSCE sends <c>null</c> for missing sections.</summary>
    private static JsonElement? Child(JsonElement parent, string name) =>
        parent.ValueKind == JsonValueKind.Object && parent.TryGetProperty(name, out var child) && child.ValueKind == JsonValueKind.Object ? child : null;

    private static bool? Bool(JsonElement row, string name) =>
        row.TryGetProperty(name, out var value) && value.ValueKind is JsonValueKind.True or JsonValueKind.False ? value.GetBoolean() : null;

    private static decimal? Number(JsonElement row, string name) =>
        row.TextOrNull(name) is { } text && decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out var value) ? value : null;

    private static DateOnly? Date(JsonElement row, string name) =>
        row.TextOrNull(name) is { } text && DateOnly.TryParseExact(text, "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;
}
