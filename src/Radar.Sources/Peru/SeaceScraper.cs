using System.Globalization;
using System.Text.Json;
using Radar.Contracts;

namespace Radar.Sources.Peru;

/// <summary>OECE/SEACE awarded supplier search, by RUC: RNP registrations (<see cref="RegistrationsCode"/>) or procurement processes received (<see cref="ProcessesCode"/>).</summary>
/// <remarks>Settings: <c>queryUrl</c>, <c>user</c> and <c>password</c> (the public account of the site), <c>maxRows</c> (200).</remarks>
public sealed class SeaceScraper(string sourceCode, IHttpClientFactory httpClientFactory, TimeProvider timeProvider) : ISourceScraper
{
    public const string RegistrationsCode = "SEACEVIG";
    public const string ProcessesCode = "SEACEPROC";
    public const string DefaultQueryUrl = "https://bi.seace.gob.pe/pentaho/plugin/cda/api/doQuery?";
    private const string DetailsUrl = "https://bi.seace.gob.pe/pentaho/api/repos/:public:ANTECEDENTES_PROVEEDORES:ANTECEDENTES_PROVEEDORES.wcdf/generatedContent";

    public string SourceCode => sourceCode;

    private bool Registrations => sourceCode == RegistrationsCode;

    private string ListName => Registrations ? "OECE/SEACE – Suppliers: RNP registrations" : "OECE/SEACE – Suppliers: processes received";

    public async Task<SourceScrapeResult> SearchAsync(SourceQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var ruc = TaxIds.Normalize(query.Subject.TaxId);
        if (ruc is null)
        {
            throw new SourceException(SearchErrorCodes.MissingTaxId, "SEACE searches by RUC and the request does not carry one.", retryable: false);
        }

        if (!TaxIds.IsValidPeruRuc(ruc))
        {
            throw new SourceException(SearchErrorCodes.InvalidTaxId, $"'{ruc}' is not a valid RUC (11 digits and a check digit).", retryable: false);
        }

        var settings = query.Settings;
        var maxRows = Math.Clamp(settings.GetInt("maxRows", 200), 1, 1000);
        using var request = new HttpRequestMessage(HttpMethod.Post, settings.GetString("queryUrl", DefaultQueryUrl))
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["userid"] = settings.GetString("user", "public"),
                ["password"] = settings.GetString("password", "key"),
                ["path"] = "/public/ANTECEDENTES_PROVEEDORES/ANTECEDENTES_PROVEEDORES.cda",
                ["dataAccessId"] = Registrations ? "QUERY_R_F3" : "QUERY_R_F5_D_DASH_PROV_RESUMEN",
                ["outputIndexId"] = "1",
                ["pageSize"] = maxRows.ToString(CultureInfo.InvariantCulture),
                ["pageStart"] = "0",
                ["paramPARAM_RUC"] = ruc,
            }),
        };
        request.Headers.Referrer = new Uri(DetailsUrl);

        var client = httpClientFactory.CreateClient(SourceHttp.ClientName);
        var json = await SourceHttp.SendTextAsync(client, request, ListName, cancellationToken);
        var retrievedAt = timeProvider.GetUtcNow();
        try
        {
            using var document = JsonDocument.Parse(json);
            var rows = document.RootElement.GetProperty("resultset").EnumerateArray()
                .Select(row => row.EnumerateArray().Select(cell => cell.ValueKind == JsonValueKind.Null ? null : cell.ToString()).ToArray())
                .ToList();
            return Registrations ? Registered(ruc, rows, retrievedAt) : Processes(ruc, rows, retrievedAt);
        }
        catch (Exception exception) when (exception is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            throw new SourceException(SearchErrorCodes.ParseError, $"SEACE did not respond with the expected format: {exception.Message}", retryable: true, exception);
        }
    }

    private SourceScrapeResult Registered(string ruc, List<string?[]> rows, DateTimeOffset retrievedAt)
    {
        if (rows.Count == 0)
        {
            return Build(ruc, retrievedAt, $"RUC {ruc} has no supplier records in the RNP (SEACE).", [], new { found = false, ruc, retrievedAt }, [], []);
        }

        var current = rows.Count(row => string.Equals(row.ElementAtOrDefault(3), "VIGENTE", StringComparison.OrdinalIgnoreCase));
        var summary = $"RUC {ruc}: {rows.Count} record(s) as a State supplier in the RNP; {current} current.";
        var payload = new { found = true, ruc, registrations = rows.Select(row => new { from = row.ElementAtOrDefault(0), to = row.ElementAtOrDefault(1), chapter = row.ElementAtOrDefault(2), status = row.ElementAtOrDefault(3), department = row.ElementAtOrDefault(4) }), retrievedAt };
        return Build(ruc, retrievedAt, summary, [Finding(ruc, summary, null)], payload, ["From", "To", "Chapter", "Status", "Department"], rows);
    }

    private SourceScrapeResult Processes(string ruc, List<string?[]> rows, DateTimeOffset retrievedAt)
    {
        if (rows.Count == 0)
        {
            return Build(ruc, retrievedAt, $"No procurement processes received for RUC {ruc} in SEACE.", [], new { found = false, ruc, retrievedAt }, [], []);
        }

        decimal Amount(string?[] row) => decimal.TryParse(row.ElementAtOrDefault(3), NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ? value : 0m;
        var total = rows.Sum(Amount);
        var calls = rows.Sum(row => int.TryParse(row.ElementAtOrDefault(4), NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ? value : 0);
        var entities = rows.Select(row => row.ElementAtOrDefault(2)).Distinct(StringComparer.OrdinalIgnoreCase).Count();
        var summary = $"RUC {ruc}: {calls} process(es) received with {entities} State entity(ies); total amount {total.ToString("N0", CultureInfo.InvariantCulture)}.";
        var payload = new { found = true, ruc, totalAmount = total, processes = calls, entities, rows = rows.Select(row => new { period = row.ElementAtOrDefault(0), modality = row.ElementAtOrDefault(1), entity = row.ElementAtOrDefault(2), amount = Amount(row), calls = row.ElementAtOrDefault(4) }), retrievedAt };
        return Build(ruc, retrievedAt, summary, [Finding(ruc, summary, total > 0 ? total : null)], payload, ["Period", "Modality", "Entity", "Amount", "Calls"], rows);
    }

    private FindingMessage Finding(string ruc, string description, decimal? amount) => new()
    {
        FindingType = FindingTypes.PublicContract,
        RiskCategory = "GovernmentPepLinks",
        Severity = Severities.Low,
        ClassifierVersion = "seace-cda-v1",
        Relevance = 1m,
        MatchedDocument = ruc,
        Score = 100m,
        Description = $"{ListName}: {description}",
        Amount = amount,
        Url = DetailsUrl,
    };

    private SourceScrapeResult Build(string ruc, DateTimeOffset retrievedAt, string summary, List<FindingMessage> findings, object payload, string[] columns, List<string?[]> rows)
    {
        var report = new EvidenceReport($"Search record – {ListName}", retrievedAt)
            .Fields("Result", new Dictionary<string, string?> { ["RUC"] = ruc, ["Summary"] = summary, ["Source"] = DetailsUrl });
        if (columns.Length > 0)
        {
            report.Table("Records", columns, rows.Select(row => (IReadOnlyList<string?>)row), "No records.");
        }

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
}
