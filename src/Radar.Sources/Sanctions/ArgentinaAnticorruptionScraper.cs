using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Radar.Contracts;
using Radar.Sources.Matching;

namespace Radar.Sources.Sanctions;

/// <summary>
/// Registers of the Oficina Anticorrupcion of Argentina (gifts to public officials and trips financed by third parties), read from its
/// open data portal: the subject is a finding when it appears as the official or as the giver / financier of a record.
/// </summary>
/// <remarks>Settings: <c>baseUrl</c>, <c>minScore</c> (0.95), <c>maxMatches</c> (10) and <c>listCacheHours</c> (24).</remarks>
public sealed class ArgentinaAnticorruptionScraper(
    ArgentinaAnticorruptionDataset dataset,
    IHttpClientFactory httpClientFactory,
    TimeProvider timeProvider,
    ILogger<ArgentinaAnticorruptionScraper> logger) : ISourceScraper, IDisposable
{
    public const string GiftsCode = "IAREGALOS";
    public const string TripsCode = "IAVIAJES";
    public const string DefaultBaseUrl = "https://datos.jus.gob.ar";

    private readonly CachedValue<CsvTable> _table = new(dataset.Title, timeProvider, logger);

    /// <summary>The gifts register.</summary>
    public static ArgentinaAnticorruptionDataset Gifts { get; } = new(
        GiftsCode,
        "Registro de obsequios a funcionarios publicos",
        "registro-de-obsequios-a-funcionarios-publicos",
        [
            new("Funcionario", ["funcionario_nombre_completo", "funcionario_apellido_completo"], "funcionario_cuil"),
            new("Obsequiador", ["obsequiador_nombre_completo", "obsequiador_apellido_completo"], "obsequiador_cuit"),
            new("Obsequiador", ["obsequiador_razon_social"], "obsequiador_cuit"),
        ],
        ["obsequio_descripcion", "obsequio_valor_estimado", "obsequio_fecha_recepcion"]);

    /// <summary>The register of trips financed by third parties.</summary>
    public static ArgentinaAnticorruptionDataset Trips { get; } = new(
        TripsCode,
        "Registro de viajes financiados por terceros",
        "registro-de-viajes-financiados-por-terceros",
        [
            new("Funcionario", ["funcionario_nombre", "funcionario_apellido"], "funcionario_cuil"),
            new("Financiador", ["financiamiento_nombres", "financiamiento_apellidos"], "financiamiento_cuit"),
            new("Financiador", ["financiamiento_razon_social"], "financiamiento_cuit"),
            new("Financiador", ["financiamiento_organismo"], null),
        ],
        ["viaje_destino", "viaje_fecha_inicio", "participacion_descripcion"]);

    public string SourceCode => dataset.Code;

    /// <summary>Reads the CSV of a register into a header index and its rows.</summary>
    public static CsvTable ParseCsv(string csv)
    {
        ArgumentNullException.ThrowIfNull(csv);

        var rows = CsvParser.Parse(csv).ToList();
        if (rows.Count < 2)
        {
            throw new SourceException(SearchErrorCodes.ParseError, "The register arrived empty or in an unknown format.", retryable: true);
        }

        var header = rows[0].Select((name, index) => (Name: name.Trim().TrimStart('\uFEFF'), Index: index)).ToDictionary(c => c.Name, c => c.Index, StringComparer.OrdinalIgnoreCase);
        return new CsvTable(header, rows.Skip(1).ToList());
    }

    /// <summary>The records that name the subject, as party (by tax id or by name) and a description of the record.</summary>
    public static IReadOnlyList<ArgentinaAnticorruptionMatch> Find(CsvTable table, ArgentinaAnticorruptionDataset dataset, SubjectDescriptor subject, decimal minScore)
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(dataset);
        ArgumentNullException.ThrowIfNull(subject);

        var taxId = TaxIds.Normalize(subject.TaxId);
        var matches = new List<ArgentinaAnticorruptionMatch>();
        foreach (var row in table.Rows)
        {
            foreach (var party in dataset.Parties)
            {
                var name = string.Join(' ', party.NameColumns.Select(column => table.Cell(row, column)).Where(value => value.Length > 0));
                var id = party.TaxIdColumn is null ? null : TaxIds.Normalize(table.Cell(row, party.TaxIdColumn));
                var byTaxId = taxId is not null && id == taxId;
                var score = name.Length == 0 ? 0m : SubjectMentionScorer.Score(subject.Name, subject.Type, name);
                if (!byTaxId && score < minScore)
                {
                    continue;
                }

                var detail = string.Join("; ", dataset.DetailPrefixes.Select(column => table.Cell(row, column)).Where(value => value.Length > 0));
                matches.Add(new ArgentinaAnticorruptionMatch(party.Role, name, byTaxId ? 1m : score, byTaxId, table.Cell(row, table.Header.ContainsKey("expediente") ? "expediente" : "numero_registro"), detail));
                break;
            }
        }

        return matches;
    }

    public async Task<SourceScrapeResult> SearchAsync(SourceQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        var settings = query.Settings;
        var subject = query.Subject;
        var baseUrl = settings.GetString("baseUrl", DefaultBaseUrl).TrimEnd('/');
        var minScore = Math.Clamp(settings.GetDecimal("minScore", 0.95m), 0.5m, 1m);
        var maxMatches = Math.Clamp(settings.GetInt("maxMatches", 10), 1, 50);
        var timeToLive = TimeSpan.FromHours(Math.Clamp(settings.GetInt("listCacheHours", 24), 1, 168));
        var client = httpClientFactory.CreateClient(SourceHttp.ClientName);
        var table = await _table.GetAsync(baseUrl, timeToLive, token => LoadAsync(client, baseUrl, token), cancellationToken);

        var found = Find(table, dataset, subject, minScore);
        var matches = found.OrderByDescending(m => m.Score).Take(maxMatches).ToList();
        var report = new EvidenceReport($"Search record - {dataset.Title}", timeProvider.GetUtcNow())
            .Fields("Search", new Dictionary<string, string?>
            {
                ["Dataset"] = $"{baseUrl}/dataset/{dataset.PackageId}",
                ["Name"] = subject.Name,
                ["Tax id"] = subject.TaxId,
                ["Records screened"] = table.Rows.Count.ToString("N0", CultureInfo.InvariantCulture),
            })
            .Table(
                "Records that name the subject",
                ["Record", "Role", "Name", "Score", "Detail"],
                matches.Select(m => (IReadOnlyList<string?>)[m.Record, m.Role, m.Name, (m.Score * 100m).ToString("0.#", CultureInfo.InvariantCulture), m.Detail]),
                "No record names the subject.");
        return new SourceScrapeResult
        {
            HasMatches = matches.Count > 0,
            MatchCount = found.Count,
            Summary = found.Count == 0
                ? $"The subject does not appear in the {dataset.Title} ({table.Rows.Count.ToString("N0", CultureInfo.InvariantCulture)} records screened)."
                : $"The subject appears in {found.Count} record(s) of the {dataset.Title}.",
            PayloadSchemaVersion = 1,
            Payload = SourceScrapeResult.ToPayload(new GacetaPayload(subject.Name, found.Count)),
            Findings =
            [
                .. matches.Select(m => new FindingMessage
                {
                    FindingType = FindingTypes.PublicContract,
                    RiskCategory = "GovernmentPepLinks",
                    Severity = Severities.Low,
                    ClassifierVersion = "name-mention-v1",
                    Relevance = Math.Round(m.Score, 3),
                    MatchedName = m.Name,
                    MatchedDocument = m.ByTaxId ? TaxIds.Normalize(subject.TaxId) : null,
                    Score = m.Score * 100m,
                    Description = $"{dataset.Title} (Oficina Anticorrupcion): appears as {m.Role.ToLowerInvariant()} in record {m.Record}. {m.Detail}".Trim(),
                    Url = $"{baseUrl}/dataset/{dataset.PackageId}",
                }),
            ],
            Evidences = [new CapturedEvidence(EvidenceKinds.Html, report.ToBytes())],
        };
    }

    public void Dispose() => _table.Dispose();

    private async Task<CsvTable> LoadAsync(HttpClient client, string baseUrl, CancellationToken cancellationToken)
    {
        var package = await SourceHttp.GetTextAsync(client, new Uri($"{baseUrl}/api/3/action/package_show?id={dataset.PackageId}"), dataset.Title, cancellationToken);
        string csvUrl;
        try
        {
            using var json = JsonDocument.Parse(package.Content);
            csvUrl = json.RootElement.GetProperty("result").GetProperty("resources").EnumerateArray()
                .Where(resource => string.Equals(resource.GetProperty("format").GetString(), "CSV", StringComparison.OrdinalIgnoreCase))
                .Select(resource => resource.GetProperty("url").GetString())
                .First(url => !string.IsNullOrEmpty(url))!;
        }
        catch (Exception exception) when (exception is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            throw new SourceException(SearchErrorCodes.ParseError, $"The dataset {dataset.PackageId} has no CSV resource.", retryable: true, exception);
        }

        var csv = await SourceHttp.GetTextAsync(client, new Uri(csvUrl), dataset.Title, cancellationToken);
        return ParseCsv(csv.Content);
    }
}
