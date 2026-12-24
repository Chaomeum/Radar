using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Azure.Core;
using Azure.Identity;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Radar.Contracts;

namespace Radar.Sources.Classification;

/// <summary>
/// Classifier on a model deployment of Azure AI Foundry, through the OpenAI v1 Responses API of the account
/// (<c>{endpoint}/openai/v1/responses</c>) with structured output (strict <c>json_schema</c>). Authentication is only Entra ID.
/// </summary>
/// <remarks>
/// The prompt, its taxonomy and the schema are fixed for <see cref="PromptVersion"/>: changing a row of the database
/// does not change what the model is asked, only a new version does. The answer is validated (criterion, date and
/// literal quote) and never fails a search: when the content filter rejects the article (HTTP 400 <c>content_filter</c>
/// or <c>incomplete_details.reason = content_filter</c>) or the call fails, the article is classified with the taxonomy
/// and a warning is logged. Credential failures and HTTP 429 pause the calls for a while.
/// </remarks>
public sealed partial class FoundryRiskClassifier : IRiskClassifier, IDisposable
{
    /// <summary>Name of the <see cref="HttpClient"/> of the classifier.</summary>
    public const string HttpClientName = "radar-foundry";

    /// <summary>Version of the prompt, its taxonomy and its schema; stored in <c>findings.classifier_version</c>.</summary>
    public const string PromptVersion = "foundry-v1";

    /// <summary>Category used when the model says the article is adverse but gives no category.</summary>
    public const string FallbackCategory = "OtherAdverse";

    private static readonly (string Code, int Number)[] Taxonomy =
    [
        ("SanctionsLists", 1),
        ("RegulatoryNonCompliance", 2),
        ("Litigation", 4),
        ("GovernmentPepLinks", 5),
        ("GovernmentSanctioned", 6),
        ("CorruptionFraud", 7),
        ("MoneyLaundering", 8),
        ("FinancialIrregularities", 9),
        ("TerrorismOrganizedCrime", 10),
        ("CyberPrivacy", 11),
        ("Environmental", 12),
        ("Antitrust", 13),
        ("OtherAdverse", 14),
    ];

    private static readonly string[] ModelInvolvements =
    [
        Involvements.Sentenced, Involvements.Accused, Involvements.Investigated, Involvements.Victim, Involvements.Mentioned,
    ];

    private static readonly JsonSerializerOptions InputJson = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private static readonly JsonSerializerOptions OutputJson = new(JsonSerializerDefaults.Web)
    {
        NumberHandling = JsonNumberHandling.AllowReadingFromString,
    };

    private static readonly TimeSpan TokenRefreshMargin = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan CredentialPause = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan DefaultRateLimitPause = TimeSpan.FromSeconds(30);

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly TokenCredential _credential;
    private readonly FoundryClassifierOptions _options;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<FoundryRiskClassifier> _logger;
    private readonly Uri _responsesUri;
    private readonly SemaphoreSlim _tokenGate = new(1, 1);
    private readonly Lock _pauseLock = new();
    private volatile CachedToken? _token;
    private DateTimeOffset _pausedUntil = DateTimeOffset.MinValue;
    private string? _pauseReason;

    public FoundryRiskClassifier(
        IHttpClientFactory httpClientFactory,
        TokenCredential credential,
        IOptions<FoundryClassifierOptions> options,
        TimeProvider timeProvider,
        ILogger<FoundryRiskClassifier> logger)
    {
        ArgumentNullException.ThrowIfNull(options);

        _options = options.Value;
        _responsesUri = ResponsesUri(_options.Endpoint);
        _httpClientFactory = httpClientFactory;
        _credential = credential;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    /// <summary>The instructions of <see cref="PromptVersion"/>, embedded in the assembly.</summary>
    public static string Instructions { get; } = LoadPrompt(PromptVersion);

    /// <summary>The categories that the model can return, with their number in the taxonomy. Category 3 is not one.</summary>
    public static IReadOnlyDictionary<string, int> CategoryNumbers { get; } =
        Taxonomy.ToDictionary(category => category.Code, category => category.Number, StringComparer.Ordinal);

    public string Version => PromptVersion;

    /// <summary><c>https://account.cognitiveservices.azure.com/</c> → <c>https://account.cognitiveservices.azure.com/openai/v1/responses</c>.</summary>
    public static Uri ResponsesUri(string? endpoint)
    {
        if (!Uri.TryCreate(endpoint, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
        {
            throw new InvalidOperationException($"{FoundryClassifierOptions.SectionName}:Endpoint must be an https URL, e.g. https://<account>.cognitiveservices.azure.com/.");
        }

        return new Uri(uri, uri.AbsolutePath.TrimEnd('/') + "/openai/v1/responses");
    }

    public async Task<RiskClassification> ClassifyAsync(RiskClassificationRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (IsPaused(out var pauseReason))
        {
            return TaxonomyRiskClassifier.Classify(request, pauseReason);
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(Math.Clamp(_options.TimeoutSeconds, 5, 300)));
        try
        {
            var token = await GetTokenAsync(timeout.Token);
            using var message = new HttpRequestMessage(HttpMethod.Post, _responsesUri)
            {
                Content = new StringContent(BuildBody(request).ToJsonString(InputJson), Encoding.UTF8, "application/json"),
            };
            message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

            var client = _httpClientFactory.CreateClient(HttpClientName);
            using var response = await client.SendAsync(message, timeout.Token);
            var body = await response.Content.ReadAsStringAsync(timeout.Token);
            return response.IsSuccessStatusCode ? Parse(request, body) : OnError(request, response, body);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Fallback(request, "timeout", $"no response in {_options.TimeoutSeconds} s");
        }
        catch (AuthenticationFailedException exception)
        {
            Pause(CredentialPause, "credential");
            return Fallback(request, "credential", exception.Message);
        }
        catch (HttpRequestException exception)
        {
            return Fallback(request, "connection", exception.Message);
        }
        catch (JsonException exception)
        {
            return Fallback(request, "invalid_output", exception.Message);
        }
    }

    public void Dispose() => _tokenGate.Dispose();

    /// <summary>
    /// The input as tested with <see cref="PromptVersion"/>:
    /// <c>{"screeningDate","subject":{"type","name","country","taxId"},"article":{"title","source","publishedAt","url","fragments"}}</c>.
    /// The country and the document are left out when they are unknown; the taxonomy goes in the prompt, not here.
    /// </summary>
    internal static string BuildInput(RiskClassificationRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        var subject = new JsonObject
        {
            ["type"] = request.Subject.Type.ToString(),
            ["name"] = request.Subject.Name,
        };
        if (!string.IsNullOrWhiteSpace(request.Subject.Country))
        {
            subject["country"] = request.Subject.Country;
        }

        if (!string.IsNullOrWhiteSpace(request.Subject.TaxId))
        {
            subject["taxId"] = request.Subject.TaxId;
        }

        var input = new JsonObject
        {
            ["screeningDate"] = request.ScreeningDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["subject"] = subject,
            ["article"] = new JsonObject
            {
                ["title"] = request.Article.Title,
                ["source"] = request.Article.Outlet,
                ["publishedAt"] = request.Article.PublishedAt?.UtcDateTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                ["url"] = request.Article.Url,
                ["fragments"] = new JsonArray([.. request.Article.Snippets.Select(snippet => (JsonNode)snippet)]),
            },
        };

        return input.ToJsonString(InputJson);
    }

    /// <summary>The JSON schema of the answer: every field required, no additional properties and no numeric limits.</summary>
    internal static JsonObject Schema() => new()
    {
        ["type"] = "object",
        ["additionalProperties"] = false,
        ["required"] = new JsonArray("isAboutSubject", "relevance", "isAdverse", "categories", "involvement", "eventDate", "summary", "evidenceQuote"),
        ["properties"] = new JsonObject
        {
            ["isAboutSubject"] = new JsonObject { ["type"] = "boolean" },
            ["relevance"] = new JsonObject { ["type"] = "number" },
            ["isAdverse"] = new JsonObject { ["type"] = "boolean" },
            ["categories"] = new JsonObject
            {
                ["type"] = "array",
                ["items"] = new JsonObject
                {
                    ["type"] = "object",
                    ["additionalProperties"] = false,
                    ["required"] = new JsonArray("code", "severity", "criterion"),
                    ["properties"] = new JsonObject
                    {
                        ["code"] = new JsonObject { ["type"] = "string", ["enum"] = new JsonArray([.. Taxonomy.Select(category => (JsonNode)category.Code)]) },
                        ["severity"] = new JsonObject { ["type"] = "string", ["enum"] = new JsonArray(Severities.Low, Severities.Medium, Severities.High) },
                        ["criterion"] = new JsonObject { ["type"] = "string" },
                    },
                },
            },
            ["involvement"] = new JsonObject { ["type"] = "string", ["enum"] = new JsonArray([.. ModelInvolvements.Select(value => (JsonNode)value)]) },
            ["eventDate"] = new JsonObject { ["type"] = new JsonArray("string", "null") },
            ["summary"] = new JsonObject { ["type"] = "string" },
            ["evidenceQuote"] = new JsonObject { ["type"] = "string" },
        },
    };

    /// <summary>The body of the Responses API call.</summary>
    internal JsonObject BuildBody(RiskClassificationRequest request)
    {
        var body = new JsonObject
        {
            ["model"] = _options.Deployment,
            ["store"] = false,
            ["instructions"] = Instructions,
            ["input"] = BuildInput(request),
            ["max_output_tokens"] = _options.MaxOutputTokens,
            ["text"] = new JsonObject
            {
                ["format"] = new JsonObject
                {
                    ["type"] = "json_schema",
                    ["name"] = "risk_classification",
                    ["strict"] = true,
                    ["schema"] = Schema(),
                },
            },
        };

        if (!string.IsNullOrWhiteSpace(_options.ReasoningEffort))
        {
            body["reasoning"] = new JsonObject { ["effort"] = _options.ReasoningEffort };
        }

        return body;
    }

    /// <summary>Reads a Responses API answer; falls back to the taxonomy when it was filtered, refused or incomplete.</summary>
    internal RiskClassification Parse(RiskClassificationRequest request, string body)
    {
        using var document = JsonDocument.Parse(body);
        var root = document.RootElement;

        var status = root.TextOrNull("status");
        if (!string.Equals(status, "completed", StringComparison.Ordinal))
        {
            var reason = root.TryGetProperty("incomplete_details", out var details) && details.ValueKind == JsonValueKind.Object ? details.TextOrNull("reason") : null;
            return reason == "content_filter" ? Fallback(request, "content_filter", "incomplete response")
                : status == "incomplete" ? Fallback(request, $"incomplete_{reason ?? "unknown"}", null)
                : Fallback(request, $"status_{status ?? "unknown"}", reason);
        }

        string? text = null;
        if (root.TryGetProperty("output", out var output) && output.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in output.EnumerateArray())
            {
                if (item.TextOrNull("type") != "message" || !item.TryGetProperty("content", out var content) || content.ValueKind != JsonValueKind.Array)
                {
                    continue;
                }

                foreach (var part in content.EnumerateArray())
                {
                    switch (part.TextOrNull("type"))
                    {
                        case "refusal":
                            return Fallback(request, "refusal", part.TextOrNull("refusal"));
                        case "output_text":
                            text ??= part.TextOrNull("text");
                            break;
                    }
                }
            }
        }

        if (string.IsNullOrWhiteSpace(text))
        {
            return Fallback(request, "empty_output", null);
        }

        var result = JsonSerializer.Deserialize<ModelOutput>(JsonObjectOf(text), OutputJson)
            ?? throw new JsonException("The model returned an empty classification.");
        return Validate(request, result);
    }

    /// <summary>Whether <paramref name="quote"/> is literally in the title or in a fragment, ignoring spaces, quotes and case.</summary>
    internal static bool IsLiteralQuote(string? quote, ClassificationArticle article)
    {
        ArgumentNullException.ThrowIfNull(article);

        var needle = NormalizeQuote(quote).Trim(' ', '"', '\'', '.', '…');
        if (needle.Length == 0)
        {
            return false;
        }

        return NormalizeQuote(article.Title).Contains(needle, StringComparison.Ordinal)
            || article.Snippets.Any(snippet => NormalizeQuote(snippet).Contains(needle, StringComparison.Ordinal));
    }

    private RiskClassification Validate(RiskClassificationRequest request, ModelOutput result)
    {
        var article = request.Article.Url ?? request.Article.Title;

        var relevance = result.Relevance;
        if (relevance is < 0 or > 1)
        {
            LogInvalidField(_logger, article, "relevance", relevance.ToString(CultureInfo.InvariantCulture), "limited to 0..1");
            relevance = Math.Clamp(relevance, 0m, 1m);
        }

        var categories = new List<RiskCategoryAssessment>();
        if (result.IsAdverse)
        {
            foreach (var group in (result.Categories ?? []).OfType<ModelCategory>().GroupBy(category => category.Code?.Trim() ?? string.Empty, StringComparer.OrdinalIgnoreCase))
            {
                var code = CategoryNumbers.Keys.FirstOrDefault(known => string.Equals(known, group.Key, StringComparison.OrdinalIgnoreCase));
                if (code is null)
                {
                    LogInvalidField(_logger, article, "categories.code", group.Key, "discarded");
                    continue;
                }

                var mostSevere = group.MaxBy(category => Severities.Rank(NormalizeSeverity(category.Severity)))!;
                categories.Add(new RiskCategoryAssessment(code, NormalizeSeverity(mostSevere.Severity), ValidCriterion(code, mostSevere.Criterion, article)));
            }

            if (categories.Count == 0)
            {
                LogInvalidField(_logger, article, "categories", "[]", $"replaced by {FallbackCategory} Low because the article is adverse");
                categories.Add(new RiskCategoryAssessment(FallbackCategory, Severities.Low));
            }
        }

        var involvement = ModelInvolvements.FirstOrDefault(value => string.Equals(value, result.Involvement?.Trim(), StringComparison.OrdinalIgnoreCase));
        if (involvement is null)
        {
            LogInvalidField(_logger, article, "involvement", result.Involvement ?? "null", $"replaced by {Involvements.Mentioned}");
            involvement = Involvements.Mentioned;
        }

        var quote = Empty(result.EvidenceQuote);
        if (quote is not null && !IsLiteralQuote(quote, request.Article))
        {
            LogInvalidField(_logger, article, "evidenceQuote", quote, "discarded because it is not a literal quote of the article");
            quote = null;
        }

        return new RiskClassification
        {
            IsAboutSubject = result.IsAboutSubject,
            Relevance = Math.Round(relevance, 3),
            IsAdverse = result.IsAdverse,
            Categories = categories,
            Involvement = involvement,
            EventDate = ValidEventDate(result.EventDate, article),
            Summary = Empty(result.Summary),
            EvidenceQuote = quote,
            ClassifierVersion = Version,
        };
    }

    /// <summary><c>7(c)</c> for CorruptionFraud; the number must be the one of the category.</summary>
    private string? ValidCriterion(string code, string? criterion, string article)
    {
        var value = criterion?.Trim();
        if (string.IsNullOrEmpty(value))
        {
            LogInvalidField(_logger, article, $"criterion of {code}", string.Empty, "left empty");
            return null;
        }

        var match = CriterionPattern().Match(value);
        if (match.Success && int.Parse(match.Groups["number"].ValueSpan, CultureInfo.InvariantCulture) == CategoryNumbers[code])
        {
            return value;
        }

        LogInvalidField(_logger, article, $"criterion of {code}", value, "discarded");
        return null;
    }

    private DateOnly? ValidEventDate(string? eventDate, string article)
    {
        var value = eventDate?.Trim();
        if (string.IsNullOrEmpty(value) || string.Equals(value, "null", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        if (DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
        {
            return date;
        }

        LogInvalidField(_logger, article, "eventDate", value, "discarded");
        return null;
    }

    /// <summary>The JSON object of the text, without code fences or text around it.</summary>
    private static string JsonObjectOf(string text)
    {
        var start = text.IndexOf('{', StringComparison.Ordinal);
        var end = text.LastIndexOf('}');
        return start >= 0 && end > start ? text[start..(end + 1)] : text;
    }

    private static string NormalizeQuote(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return string.Empty;
        }

        var builder = new StringBuilder(text.Length);
        var pendingSpace = false;
        foreach (var c in text)
        {
            if (char.IsWhiteSpace(c))
            {
                pendingSpace = builder.Length > 0;
                continue;
            }

            if (pendingSpace)
            {
                builder.Append(' ');
                pendingSpace = false;
            }

            switch (c)
            {
                case '“' or '”' or '„' or '«' or '»' or '″':
                    builder.Append('"');
                    break;
                case '‘' or '’' or '‚' or '′' or '`' or '´':
                    builder.Append('\'');
                    break;
                case '–' or '—':
                    builder.Append('-');
                    break;
                case '…':
                    builder.Append("...");
                    break;
                default:
                    builder.Append(char.ToLowerInvariant(c));
                    break;
            }
        }

        return builder.ToString();
    }

    private static string NormalizeSeverity(string? severity) => Severities.Normalize(severity) ?? Severities.Medium;

    private static string? Empty(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    private static bool IsContentFilter(string body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            if (!document.RootElement.TryGetProperty("error", out var error) || error.ValueKind != JsonValueKind.Object)
            {
                return false;
            }

            var inner = error.TryGetProperty("innererror", out var innerError) ? innerError.TextOrNull("code") : null;
            return error.TextOrNull("code") == "content_filter" || inner == "ResponsibleAIPolicyViolation";
        }
        catch (JsonException)
        {
            return body.Contains("content_filter", StringComparison.OrdinalIgnoreCase);
        }
    }

    private static string LoadPrompt(string version)
    {
        var assembly = typeof(FoundryRiskClassifier).Assembly;
        var name = $"Radar.Sources.Classification.Prompts.{version}.txt";
        using var stream = assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"The prompt {name} is not embedded in {assembly.GetName().Name}.");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd().ReplaceLineEndings("\n").Trim();
    }

    private RiskClassification OnError(RiskClassificationRequest request, HttpResponseMessage response, string body)
    {
        var status = (int)response.StatusCode;
        if (response.StatusCode == HttpStatusCode.BadRequest && IsContentFilter(body))
        {
            return Fallback(request, "content_filter", "HTTP 400");
        }

        switch (response.StatusCode)
        {
            case HttpStatusCode.TooManyRequests:
                Pause(response.Headers.RetryAfter?.Delta ?? DefaultRateLimitPause, "rate_limited");
                return Fallback(request, "rate_limited", "HTTP 429");
            case HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden or HttpStatusCode.NotFound:
                Pause(CredentialPause, $"http_{status}");
                return Fallback(request, $"http_{status}", Shorten(body));
            default:
                return Fallback(request, $"http_{status}", Shorten(body));
        }
    }

    private static string Shorten(string body) => body.Length <= 300 ? body : body[..300];

    private RiskClassification Fallback(RiskClassificationRequest request, string reason, string? detail)
    {
        LogFallback(_logger, _options.Deployment, reason, detail ?? string.Empty, request.Article.Url ?? request.Article.Title);
        return TaxonomyRiskClassifier.Classify(request, reason);
    }

    private bool IsPaused(out string reason)
    {
        lock (_pauseLock)
        {
            reason = $"paused_{_pauseReason}";
            return _timeProvider.GetUtcNow() < _pausedUntil;
        }
    }

    private void Pause(TimeSpan duration, string reason)
    {
        lock (_pauseLock)
        {
            var until = _timeProvider.GetUtcNow() + duration;
            if (until > _pausedUntil)
            {
                _pausedUntil = until;
                _pauseReason = reason;
            }
        }
    }

    private async Task<string> GetTokenAsync(CancellationToken cancellationToken)
    {
        if (_token is { } cached && cached.ExpiresOn - TokenRefreshMargin > _timeProvider.GetUtcNow())
        {
            return cached.Value;
        }

        await _tokenGate.WaitAsync(cancellationToken);
        try
        {
            if (_token is { } current && current.ExpiresOn - TokenRefreshMargin > _timeProvider.GetUtcNow())
            {
                return current.Value;
            }

            var token = await _credential.GetTokenAsync(new TokenRequestContext([_options.Scope]), cancellationToken);
            _token = new CachedToken(token.Token, token.ExpiresOn);
            return token.Token;
        }
        finally
        {
            _tokenGate.Release();
        }
    }

    [GeneratedRegex(@"^(?<number>\d{1,2})\([a-g]\)$")]
    private static partial Regex CriterionPattern();

    [LoggerMessage(Level = LogLevel.Warning, Message = "Foundry deployment {Deployment} did not classify {Article}: {Reason} {Detail}. The taxonomy classifier was used instead.")]
    private static partial void LogFallback(ILogger logger, string deployment, string reason, string detail, string article);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Foundry classification of {Article}: {Field} '{Value}' is not valid and was {Action}.")]
    private static partial void LogInvalidField(ILogger logger, string article, string field, string value, string action);

    private sealed record CachedToken(string Value, DateTimeOffset ExpiresOn);

    private sealed record ModelOutput(
        bool IsAboutSubject,
        decimal Relevance,
        bool IsAdverse,
        IReadOnlyList<ModelCategory?>? Categories,
        string? Involvement,
        string? EventDate,
        string? Summary,
        string? EvidenceQuote);

    private sealed record ModelCategory(string? Code, string? Severity, string? Criterion);
}
