using System.Globalization;
using System.Text.Json;
using Radar.Contracts;

namespace Radar.Sources.Peru;

/// <summary>INDECOPI "Know who you buy from", by RUC or DNI: complaints and sanctions (<see cref="ComplaintsCode"/>) or fines (<see cref="FinesCode"/>).</summary>
/// <remarks>
/// Uses the same OAuth client as the public site. Settings: <c>tokenUrl</c>, <c>apiUrl</c>, <c>username</c>, <c>password</c>,
/// <c>clientId</c>, <c>clientSecret</c> (credentials of the public app, kept in the source settings) and <c>maxSanctions</c> (20).
/// </remarks>
public sealed class IndecopiScraper(string sourceCode, IHttpClientFactory httpClientFactory, TimeProvider timeProvider) : ISourceScraper
{
    public const string ComplaintsCode = "INDECOPI";
    public const string FinesCode = "INDECOPIMULTA";
    private const string DetailsUrl = "https://enlinea.indecopi.gob.pe/miraaquienlecompras/#/inicio";
    public const string DefaultTokenUrl = "https://servicios.indecopi.gob.pe/appTodosServicioAutorizacion/oauth/token";
    public const string DefaultApiUrl = "https://servicios.indecopi.gob.pe/appDPCMAQLCApi/api";

    public string SourceCode => sourceCode;

    private bool Fines => sourceCode == FinesCode;

    private string ListName => Fines ? "INDECOPI – Know who you buy from (fines)" : "INDECOPI – Know who you buy from (complaints and sanctions)";

    public async Task<SourceScrapeResult> SearchAsync(SourceQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var document = TaxIds.Normalize(query.Subject.TaxId);
        if (document is null)
        {
            throw new SourceException(SearchErrorCodes.MissingTaxId, "INDECOPI searches by RUC or DNI and the request carries neither.", retryable: false);
        }

        var settings = query.Settings;
        var client = httpClientFactory.CreateClient(SourceHttp.ClientName);
        var token = await TokenAsync(client, settings, cancellationToken);
        var apiUrl = settings.GetString("apiUrl", DefaultApiUrl).TrimEnd('/');
        using var request = new HttpRequestMessage(HttpMethod.Get, $"{apiUrl}/detalleEmpresa?pNuDocumento={Uri.EscapeDataString(document)}&pDtInicio=&pDtFin=&pChTipo=TD");
        request.Headers.Authorization = new("Bearer", token);
        var json = await SourceHttp.SendTextAsync(client, request, ListName, cancellationToken);
        var retrievedAt = timeProvider.GetUtcNow();
        try
        {
            using var parsed = JsonDocument.Parse(json);
            return Build(parsed.RootElement, document, Math.Clamp(settings.GetInt("maxSanctions", 20), 1, 200), retrievedAt);
        }
        catch (JsonException exception)
        {
            throw new SourceException(SearchErrorCodes.ParseError, $"INDECOPI did not respond with valid JSON: {exception.Message}", retryable: true, exception);
        }
    }

    private async Task<string> TokenAsync(HttpClient client, SourceSettings settings, CancellationToken cancellationToken)
    {
        var password = settings.GetString("password", string.Empty);
        var secret = settings.GetString("clientSecret", string.Empty);
        if (password.Length == 0 || secret.Length == 0)
        {
            throw new SourceException(SearchErrorCodes.SourceUnavailable, "INDECOPI has no credentials configured for the public application (password and clientSecret).", retryable: false)
            {
                Fault = new SourceFault(SourceFaultKinds.Ours, null, "MissingCredentials"),
            };
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, settings.GetString("tokenUrl", DefaultTokenUrl))
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["username"] = settings.GetString("username", "appDPCMAQLCApi"),
                ["password"] = password,
                ["grant_type"] = "password",
                ["client_id"] = settings.GetString("clientId", "MIRA_AQL_COMPRAS"),
                ["client_secret"] = secret,
            }),
        };
        var json = await SourceHttp.SendTextAsync(client, request, ListName, cancellationToken);
        try
        {
            using var parsed = JsonDocument.Parse(json);
            return parsed.RootElement.GetProperty("access_token").GetString()
                ?? throw new SourceException(SearchErrorCodes.SourceUnavailable, "INDECOPI did not deliver the access token.", retryable: true);
        }
        catch (Exception exception) when (exception is JsonException or KeyNotFoundException)
        {
            throw new SourceException(SearchErrorCodes.ParseError, "INDECOPI responded with a token in an unexpected format.", retryable: true, exception);
        }
    }

    internal SourceScrapeResult Build(JsonElement root, string document, int max, DateTimeOffset retrievedAt)
    {
        if (root.ValueKind != JsonValueKind.Object ||
            !root.TryGetProperty("lstDetalleCabecera", out var headers) || headers.ValueKind != JsonValueKind.Array)
        {
            throw InvalidResponse("lstDetalleCabecera");
        }

        if ((root.TryGetProperty("error", out var error) && error.ValueKind is not (JsonValueKind.Null or JsonValueKind.False)) ||
            (root.TryGetProperty("success", out var success) && success.ValueKind == JsonValueKind.False))
        {
            throw new SourceException(SearchErrorCodes.SourceUnavailable, "INDECOPI reported an unsuccessful query.", retryable: true);
        }

        if (headers.GetArrayLength() == 0)
        {
            if (root.TryGetProperty("lstSanciones", out var details) && details.ValueKind != JsonValueKind.Null &&
                (details.ValueKind != JsonValueKind.Array || details.GetArrayLength() > 0))
            {
                throw InvalidResponse("lstSanciones");
            }

            return Empty(document, retrievedAt, $"No records in INDECOPI for document {document}.");
        }

        var header = headers[0];
        var name = header.TextOrNull("vc_RAZON_SOCIAL");
        var sanctionsTotal = Integer(header, "num_SANCIONES", required: !Fines);
        var complaints = Integer(header, "num_DENUNCIAS", required: !Fines);
        var claims = Integer(header, "num_RECLAMOS");
        var fineUit = Number(header, "num_MULTAS", required: Fines);
        var sanctions = root.TryGetProperty("lstSanciones", out var list) && list.ValueKind == JsonValueKind.Array
            ? list.EnumerateArray().Select(item => new
            {
                year = item.TextOrNull("ch_ANIO_MULTA"),
                subject = item.TextOrNull("vc_MATERIA"),
                fact = item.TextOrNull("vc_HECHO_INFRACTOR"),
                resolution = item.TextOrNull("vc_RESOLUCION"),
                date = item.TextOrNull("vc_FECHAR"),
                uit = Number(item, "nu_UIT_ACTUAL"),
            }).OrderByDescending(item => item.date).ToList()
            : [];

        var findings = new List<FindingMessage>();
        string summary;
        if (Fines)
        {
            summary = fineUit > 0
                ? $"{name ?? document}: INDECOPI fines of {fineUit.ToString("N2", CultureInfo.InvariantCulture)} UIT in {sanctionsTotal} sanction(s)."
                : $"{name ?? document}: no fines recorded in INDECOPI.";
            if (fineUit > 0)
            {
                findings.Add(Finding(Severities.Medium, name, document, summary, sanctions.Select(s => s.date).FirstOrDefault()));
            }
        }
        else
        {
            summary = sanctionsTotal > 0 || complaints > 0
                ? $"{name ?? document}: {sanctionsTotal} sanction(s) and {complaints} complaint(s) before INDECOPI ({claims} claim(s))."
                : $"{name ?? document}: no sanctions or complaints in INDECOPI.";
            if (sanctionsTotal > 0 || complaints > 0)
            {
                var severity = sanctionsTotal >= 100 ? Severities.Medium : Severities.Low;
                findings.Add(Finding(severity, name, document, summary, sanctions.Select(s => s.date).FirstOrDefault()));
            }
        }

        var payload = new { found = true, document, name, sanctions = sanctionsTotal, complaints, claims, finesUit = fineUit, latest = sanctions.Take(max), sourceUrl = DetailsUrl, retrievedAt };
        var report = new EvidenceReport($"Search record – {ListName}", retrievedAt)
            .Fields("Result", new Dictionary<string, string?> { ["Summary"] = summary, ["Source"] = DetailsUrl })
            .Table("Latest sanctions", ["Date", "Subject matter", "Infringing act", "Resolution", "UIT"], sanctions.Take(max).Select(s => (IReadOnlyList<string?>)[s.date, s.subject, s.fact, s.resolution, s.uit.ToString("N2", CultureInfo.InvariantCulture)]), "No sanctions.");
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

    private FindingMessage Finding(string severity, string? name, string document, string description, string? date) => new()
    {
        FindingType = FindingTypes.Sanction,
        RiskCategory = "OtherAdverse",
        Severity = severity,
        ClassifierVersion = "indecopi-api-v1",
        Relevance = 1m,
        MatchedName = name,
        MatchedDocument = document,
        Score = 100m,
        Description = $"{ListName}: {description}",
        EventDate = DateOnly.TryParse(date, CultureInfo.InvariantCulture, out var parsed) ? parsed : null,
        Url = DetailsUrl,
    };

    private static SourceScrapeResult Empty(string document, DateTimeOffset retrievedAt, string summary) => new()
    {
        HasMatches = false,
        MatchCount = 0,
        Summary = summary,
        PayloadSchemaVersion = 1,
        Payload = SourceScrapeResult.ToPayload(new { found = false, document, retrievedAt }),
    };

    private static SourceException InvalidResponse(string field) =>
        new(SearchErrorCodes.ParseError, $"INDECOPI returned a missing or invalid {field} field.", retryable: true);

    private static decimal Number(JsonElement row, string name, bool required = false)
    {
        var text = row.ScalarTextOrNull(name);
        if (text is null && !required)
        {
            return 0m;
        }

        return decimal.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value)
            ? value : throw InvalidResponse(name);
    }

    private static int Integer(JsonElement row, string name, bool required = false)
    {
        var value = Number(row, name, required);
        return value <= int.MaxValue && decimal.IsInteger(value) ? (int)value : throw InvalidResponse(name);
    }
}
