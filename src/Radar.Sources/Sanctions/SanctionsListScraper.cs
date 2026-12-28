using System.Globalization;
using Microsoft.Extensions.Logging;
using Radar.Contracts;
using Radar.Sources.Matching;

namespace Radar.Sources.Sanctions;

/// <summary>
/// Base of the sanctions lists: downloads the list (kept in memory for <c>listCacheHours</c>), screens the subject
/// by name and document, and returns one <see cref="FindingTypes.Sanction"/> finding per possible match.
/// </summary>
/// <remarks>Settings: <c>minScore</c> (85), <c>maxMatches</c> (25) and <c>listCacheHours</c> (6).</remarks>
public abstract class SanctionsListScraper : ISourceScraper, IDisposable
{
    /// <summary>Version of the matching rules, stored in every finding.</summary>
    public const string ClassifierVersion = "name-match-v2";

    private const string TypeWarning = "No match for the selected type. An identical normalized name exists under another type. Verify the subject type.";
    /// <summary>From this name score a match is strong (High); below it is a possible homonym (Low).</summary>
    private const double StrongScore = 95;

    /// <summary>The settings that only tune the screening; any other one, a new address included, changes what is downloaded.</summary>
    private static readonly string[] SettingsOutsideTheDownload = ["minScore", "maxMatches", "listCacheHours"];

    private const int MaxProgramsShown = 2;
    private const int MaxProgramLength = 90;

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly CachedValue<SanctionsList> _list;

    protected SanctionsListScraper(string sourceCode, string listName, IHttpClientFactory httpClientFactory, TimeProvider timeProvider, ILogger logger)
    {
        SourceCode = sourceCode;
        ListName = listName;
        TimeProvider = timeProvider;
        _httpClientFactory = httpClientFactory;
        _list = new CachedValue<SanctionsList>(listName, timeProvider, logger);
    }

    public string SourceCode { get; }

    /// <summary>Name of the list, as the analyst reads it.</summary>
    protected string ListName { get; }

    protected TimeProvider TimeProvider { get; }

    public async Task<SourceScrapeResult> SearchAsync(SourceQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        var settings = query.Settings;
        var client = _httpClientFactory.CreateClient(SourceHttp.ClientName);
        var timeToLive = TimeSpan.FromHours(Math.Clamp(settings.GetInt("listCacheHours", 6), 1, 168));
        var list = await _list.GetAsync(settings.Fingerprint(SettingsOutsideTheDownload), timeToLive, token => LoadAsync(client, settings, token), cancellationToken);

        var minScore = Math.Clamp(settings.GetDecimal("minScore", 85), 50, 100);
        var maxMatches = Math.Clamp(settings.GetInt("maxMatches", 25), 1, 100);
        var subject = query.Subject;
        var matches = SanctionsScreener.Screen(list, subject, (double)minScore, maxMatches);
        var wanted = subject.Type == SubjectType.Person ? SanctionsEntryKind.Individual : SanctionsEntryKind.Entity;
        var screened = list.Entries.Count(entry => entry.Entry.Kind == wanted);

        var payload = new SanctionsPayload
        {
            List = list.ListName,
            ListUrl = list.SourceUrl,
            ListDate = list.PublishedAt,
            RetrievedAt = list.RetrievedAt,
            EntriesScreened = screened,
            OtherTypeNameMatch = SourceCode == OfacScraper.Code && matches.Count == 0 && OfacScraper.HasOtherTypeName(list, subject) ? true : null,
            MinScore = minScore,
            Query = new SanctionsQueryPayload
            {
                Name = subject.Name,
                NormalizedName = NameNormalizer.Normalize(subject.Name, subject.Type),
                Type = subject.Type,
                TaxId = subject.TaxId,
            },
            Matches = [.. matches.Select(ToPayload)],
        };

        return new SourceScrapeResult
        {
            HasMatches = matches.Count > 0,
            MatchCount = matches.Count,
            Summary = payload.OtherTypeNameMatch == true
                ? TypeWarning
                : Summarize(matches, screened, list),
            PayloadSchemaVersion = SanctionsPayload.SchemaVersion,
            Payload = SourceScrapeResult.ToPayload(payload),
            Findings = [.. matches.Select(ToFinding)],
            Evidences = [new CapturedEvidence(EvidenceKinds.Html, BuildReport(payload).ToBytes())],
        };
    }

    public void Dispose()
    {
        Dispose(disposing: true);
        GC.SuppressFinalize(this);
    }

    /// <summary>Downloads and parses the list.</summary>
    protected abstract Task<SanctionsList> LoadAsync(HttpClient client, SourceSettings settings, CancellationToken cancellationToken);

    /// <summary>Builds the in-memory list; a list without entries is a download or format failure, never "no sanctions".</summary>
    protected SanctionsList BuildList(string listUrl, DateTimeOffset? publishedAt, IReadOnlyCollection<SanctionsEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        if (entries.Count == 0)
        {
            throw new SourceException(SearchErrorCodes.ParseError, $"The {ListName} list arrived empty or in an unknown format.", retryable: true);
        }

        return SanctionsList.Build(SourceCode, ListName, listUrl, publishedAt, TimeProvider.GetUtcNow(), entries);
    }

    /// <summary>Runs a parser and turns the format errors into a retryable <see cref="SearchErrorCodes.ParseError"/>.</summary>
    protected T Parse<T>(Func<T> parser)
    {
        ArgumentNullException.ThrowIfNull(parser);
        try
        {
            return parser();
        }
        catch (Exception exception) when (exception is System.Xml.XmlException or System.Text.Json.JsonException or FormatException)
        {
            throw new SourceException(SearchErrorCodes.ParseError, $"The {ListName} list does not have the expected format: {exception.Message}", retryable: true, exception);
        }
    }

    protected virtual void Dispose(bool disposing)
    {
        if (disposing)
        {
            _list.Dispose();
        }
    }

    private static SanctionsMatchPayload ToPayload(SanctionsMatch match) => new()
    {
        EntryId = match.Entry.EntryId,
        Name = match.Entry.PrimaryName,
        MatchedName = match.MatchedName,
        Kind = match.Entry.Kind,
        MatchType = match.Kind,
        Score = (decimal)match.Score,
        NameScore = (decimal)match.NameScore,
        MatchedDocument = match.MatchedDocument,
        Programs = match.Entry.Programs,
        Aliases = match.Entry.Aliases,
        Remarks = match.Entry.Remarks,
        ListedOn = match.Entry.ListedOn,
        ReferenceNumber = match.Entry.ReferenceNumber,
        Nationalities = match.Entry.Nationalities,
        DetailsUrl = match.Entry.DetailsUrl,
    };

    private static string Score(double score) => score.ToString("0.#", CultureInfo.InvariantCulture);

    private static string MatchText(SanctionsMatchKind kind) => kind switch
    {
        SanctionsMatchKind.NameAndDocument => "name and document",
        SanctionsMatchKind.Document => "document",
        _ => "name",
    };

    private FindingMessage ToFinding(SanctionsMatch match)
    {
        var strong = match.MatchedDocument is not null || match.Score >= StrongScore;
        var reason = match.MatchedDocument is not null
            ? $"the document {match.MatchedDocument} matches"
            : strong
                ? $"name matching '{match.MatchedName}' ({Score(match.NameScore)}/100)"
                : $"possible namesake: name partially similar to '{match.MatchedName}' ({Score(match.NameScore)}/100), verify with other data";
        var programs = ProgramsText(match.Entry.Programs);

        return new FindingMessage
        {
            FindingType = FindingTypes.Sanction,
            RiskCategory = "SanctionsLists",
            Severity = strong ? Severities.High : Severities.Low,
            ClassifierVersion = ClassifierVersion,
            Relevance = Math.Round((decimal)match.Score / 100m, 3),
            MatchedName = match.MatchedName,
            MatchedDocument = match.MatchedDocument,
            Score = (decimal)match.Score,
            Description = $"Possible match in {ListName}: {match.Entry.PrimaryName} – {reason}.{programs}",
            EventDate = match.Entry.ListedOn,
            Url = match.Entry.DetailsUrl,
        };
    }

    /// <summary>The first programs, shortened; the full list stays in the payload and in the evidence.</summary>
    private static string ProgramsText(IReadOnlyList<string> programs)
    {
        var distinct = programs
            .Select(program => program.Length > MaxProgramLength ? string.Concat(program.AsSpan(0, MaxProgramLength - 1), "…") : program)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (distinct.Count == 0)
        {
            return string.Empty;
        }

        var shown = string.Join("; ", distinct.Take(MaxProgramsShown));
        var more = distinct.Count > MaxProgramsShown ? $" and {distinct.Count - MaxProgramsShown} more" : string.Empty;
        return $" Programs: {shown}{more}.";
    }

    private string Summarize(IReadOnlyList<SanctionsMatch> matches, int screened, SanctionsList list)
    {
        var date = list.PublishedAt is { } published ? $" (list of {published:yyyy-MM-dd})" : string.Empty;
        if (matches.Count == 0)
        {
            return $"No matches in {ListName}{date}: {screened.ToString("N0", CultureInfo.InvariantCulture)} records were screened.";
        }

        var best = matches[0];
        var count = matches.Count == 1 ? "1 possible match" : $"{matches.Count} possible matches";
        return $"{count} in {ListName}{date}. Main one: {best.Entry.PrimaryName} ({Score(best.Score)}/100, by {MatchText(best.Kind)}).";
    }

    private EvidenceReport BuildReport(SanctionsPayload payload)
    {
        var report = new EvidenceReport($"Search record – {ListName}", TimeProvider.GetUtcNow())
            .Fields("Search", new Dictionary<string, string?>
            {
                ["List"] = payload.List,
                ["List URL"] = payload.ListUrl,
                ["List date"] = payload.ListDate?.ToString("yyyy-MM-dd HH:mm 'UTC'", CultureInfo.InvariantCulture),
                ["List downloaded"] = payload.RetrievedAt.ToString("yyyy-MM-dd HH:mm 'UTC'", CultureInfo.InvariantCulture),
                ["Subject"] = payload.Query.Name,
                ["Type"] = payload.Query.Type == SubjectType.Person ? "Person" : "Company",
                ["Document"] = payload.Query.TaxId,
                ["Normalized name"] = payload.Query.NormalizedName,
                ["Minimum score"] = payload.MinScore.ToString("0.#", CultureInfo.InvariantCulture),
                ["Records screened"] = payload.EntriesScreened.ToString("N0", CultureInfo.InvariantCulture),
            });

        return report.Table(
            "Possible matches",
            ["Record", "Name in the list", "Closest name", "Matches by", "Score", "Document", "Programs", "Detail"],
            payload.Matches.Select(match => (IReadOnlyList<string?>)
            [
                match.EntryId,
                match.Name,
                match.MatchedName,
                MatchText(match.MatchType),
                match.Score.ToString("0.#", CultureInfo.InvariantCulture),
                match.MatchedDocument,
                string.Join(", ", match.Programs),
                match.DetailsUrl,
            ]),
            payload.OtherTypeNameMatch == true
                ? TypeWarning
                : "No matches were found with the configured minimum score.");
    }
}
