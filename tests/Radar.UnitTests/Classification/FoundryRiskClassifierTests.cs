using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json.Nodes;
using Azure.Identity;
using Radar.Contracts;
using Radar.Sources.Classification;
using Radar.UnitTests.Support;

namespace Radar.UnitTests.Classification;

public sealed class FoundryRiskClassifierTests
{
    private const string Title = "Fiscalía investiga a Constructora Andina por sobornos";
    private const string Snippet = "La Fiscalía investiga a “Constructora Andina SAC” por el pago de sobornos a funcionarios.";

    private static readonly RiskClassificationRequest Request = ClassificationRequests.For(
        ClassificationRequests.Andina,
        Title,
        [ClassificationRequests.Category(7, "CorruptionFraud", "Corrupción y fraude", Severities.Medium, ("es", "soborno"))],
        [Snippet]);

    [Fact]
    public async Task the_article_goes_to_the_responses_api_of_the_account_with_an_entra_token_and_the_strict_schema()
    {
        using var harness = new FoundryHarness(_ => FoundryHarness.Completed(Output().ToJsonString()));

        var result = await harness.Classifier.ClassifyAsync(Request, CancellationToken.None);

        Assert.Equal(HttpMethod.Post, harness.Handler.LastMethod);
        Assert.Equal(new Uri("https://account.cognitiveservices.azure.com/openai/v1/responses"), harness.Handler.LastUri);
        Assert.Equal("Bearer token-1", harness.Handler.LastAuthorization);
        Assert.Equal(FoundryRiskClassifier.HttpClientName, harness.Factory.LastName);
        Assert.Equal(["https://cognitiveservices.azure.com/.default"], harness.Credential.LastScopes!);

        var body = JsonNode.Parse(harness.Handler.LastBody!)!.AsObject();
        Assert.Equal("radar", (string?)body["model"]);
        Assert.False((bool)body["store"]!);
        Assert.Equal(FoundryRiskClassifier.Instructions, (string?)body["instructions"]);
        Assert.Equal(FoundryRiskClassifier.BuildInput(Request), (string?)body["input"]);
        Assert.Equal(4000, (int)body["max_output_tokens"]!);
        Assert.False(body.ContainsKey("reasoning"));

        var format = body["text"]!["format"]!;
        Assert.Equal("json_schema", (string?)format["type"]);
        Assert.Equal("risk_classification", (string?)format["name"]);
        Assert.True((bool)format["strict"]!);
        Assert.True(JsonNode.DeepEquals(FoundryRiskClassifier.Schema(), format["schema"]));

        Assert.Null(result.FallbackReason);
        Assert.Equal(FoundryRiskClassifier.PromptVersion, result.ClassifierVersion);
        Assert.True(result.IsAboutSubject);
        Assert.Equal(0.8m, result.Relevance);
        Assert.True(result.IsAdverse);
        Assert.Equal([new RiskCategoryAssessment("CorruptionFraud", Severities.Medium, "7(c)")], result.Categories);
        Assert.Equal(Involvements.Investigated, result.Involvement);
        Assert.Equal("La empresa es investigada por el pago de sobornos.", result.Summary);
        Assert.Equal(Snippet, result.EvidenceQuote);
    }

    [Fact]
    public async Task the_deployment_the_output_limit_and_the_reasoning_effort_come_from_the_options()
    {
        using var harness = new FoundryHarness(
            _ => FoundryHarness.Completed(Output().ToJsonString()),
            options =>
            {
                options.Deployment = "gpt-5-mini";
                options.MaxOutputTokens = 1200;
                options.ReasoningEffort = "low";
            });

        await harness.Classifier.ClassifyAsync(Request, CancellationToken.None);

        var body = JsonNode.Parse(harness.Handler.LastBody!)!;
        Assert.Equal("gpt-5-mini", (string?)body["model"]);
        Assert.Equal(1200, (int)body["max_output_tokens"]!);
        Assert.Equal("low", (string?)body["reasoning"]!["effort"]);
    }

    [Fact]
    public void the_schema_is_strict_at_every_level()
    {
        var objects = ObjectSchemas(FoundryRiskClassifier.Schema()).ToList();

        Assert.Equal(2, objects.Count);
        Assert.All(objects, schema =>
        {
            Assert.False((bool)schema["additionalProperties"]!);
            Assert.Equal(
                schema["properties"]!.AsObject().Select(property => property.Key).Order(StringComparer.Ordinal),
                schema["required"]!.AsArray().Select(name => (string)name!).Order(StringComparer.Ordinal));
        });
    }

    [Theory]
    [InlineData("https://account.cognitiveservices.azure.com/")]
    [InlineData("https://account.cognitiveservices.azure.com")]
    public void the_responses_api_is_under_the_endpoint_of_the_account(string endpoint)
    {
        Assert.Equal(new Uri("https://account.cognitiveservices.azure.com/openai/v1/responses"), FoundryRiskClassifier.ResponsesUri(endpoint));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("http://account.cognitiveservices.azure.com/")]
    [InlineData("account.cognitiveservices.azure.com")]
    public void the_endpoint_must_be_an_https_url(string? endpoint)
    {
        Assert.Throws<InvalidOperationException>(() => new FoundryHarness(_ => throw new InvalidOperationException(), options => options.Endpoint = endpoint));
    }

    [Theory]
    [InlineData("1.7", "1")]
    [InlineData("-0.2", "0")]
    [InlineData("0.12345", "0.123")]
    public void the_relevance_is_limited_to_0_1_and_rounded(string relevance, string expected)
    {
        var output = Output();
        output["relevance"] = JsonNode.Parse(relevance);

        Assert.Equal(decimal.Parse(expected, CultureInfo.InvariantCulture), Parse(output).Relevance);
    }

    [Fact]
    public void the_codes_are_read_without_case_or_spaces_and_the_unknown_ones_are_dropped()
    {
        var output = Output();
        output["categories"] = new JsonArray(Category(" corruptionfraud ", "Medium", "7(c)"), Category("Bribery", "High", "7(c)"));

        Assert.Equal([new RiskCategoryAssessment("CorruptionFraud", Severities.Medium, "7(c)")], Parse(output).Categories);
    }

    [Fact]
    public void a_repeated_category_keeps_its_most_severe_assessment_and_an_unknown_severity_is_medium()
    {
        var output = Output();
        output["categories"] = new JsonArray(
            Category("CorruptionFraud", "Low", "7(a)"),
            Category("CorruptionFraud", "High", "7(d)"),
            Category("Litigation", "Critical", "4(c)"));

        Assert.Equal(
            [new RiskCategoryAssessment("CorruptionFraud", Severities.High, "7(d)"), new RiskCategoryAssessment("Litigation", Severities.Medium, "4(c)")],
            Parse(output).Categories);
    }

    [Theory]
    [InlineData("7(c)", "7(c)")]
    [InlineData(" 7(g) ", "7(g)")]
    [InlineData("8(c)", null)]
    [InlineData("7(h)", null)]
    [InlineData("7c", null)]
    [InlineData("", null)]
    public void the_criterion_must_be_a_letter_of_the_number_of_the_category(string criterion, string? expected)
    {
        var output = Output();
        output["categories"] = new JsonArray(Category("CorruptionFraud", "Medium", criterion));

        Assert.Equal(expected, Assert.Single(Parse(output).Categories).Criterion);
    }

    [Fact]
    public void an_adverse_article_without_a_valid_category_gets_the_catch_all_one()
    {
        var output = Output();
        output["categories"] = new JsonArray(Category("Bribery", "High", "7(c)"));

        Assert.Equal([new RiskCategoryAssessment(FoundryRiskClassifier.FallbackCategory, Severities.Low)], Parse(output).Categories);
    }

    [Fact]
    public void the_categories_of_an_article_that_is_not_adverse_are_ignored()
    {
        var output = Output();
        output["isAdverse"] = false;

        var result = Parse(output);

        Assert.False(result.IsAdverse);
        Assert.Empty(result.Categories);
    }

    [Theory]
    [InlineData(" investigated ", Involvements.Investigated)]
    [InlineData("SENTENCED", Involvements.Sentenced)]
    [InlineData("Witness", Involvements.Mentioned)]
    [InlineData(null, Involvements.Mentioned)]
    public void an_unknown_involvement_is_mentioned(string? involvement, string expected)
    {
        var output = Output();
        output["involvement"] = involvement;

        Assert.Equal(expected, Parse(output).Involvement);
    }

    [Theory]
    [InlineData("2026-10-15", "2026-10-15")]
    [InlineData("15/10/2026", null)]
    [InlineData("null", null)]
    [InlineData(null, null)]
    public void the_event_date_must_be_iso(string? eventDate, string? expected)
    {
        var output = Output();
        output["eventDate"] = eventDate;
        DateOnly? date = expected is null ? null : DateOnly.Parse(expected, CultureInfo.InvariantCulture);

        Assert.Equal(date, Parse(output).EventDate);
    }

    [Fact]
    public void a_blank_summary_is_null()
    {
        var output = Output();
        output["summary"] = "  ";

        Assert.Null(Parse(output).Summary);
    }

    [Theory]
    [InlineData("la fiscalía investiga a \"Constructora  Andina SAC\" por el pago de sobornos", true)]
    [InlineData("«Fiscalía investiga a Constructora Andina por sobornos.»", true)]
    [InlineData("La Fiscalía investiga a Constructora Andina por coimas", false)]
    [InlineData("Fiscalía investiga … por sobornos", false)]
    [InlineData(" \" ", false)]
    public void the_evidence_quote_must_be_literal_in_the_title_or_a_fragment(string quote, bool literal)
    {
        Assert.Equal(literal, FoundryRiskClassifier.IsLiteralQuote(quote, Request.Article));

        var output = Output();
        output["evidenceQuote"] = quote;
        Assert.Equal(literal ? quote.Trim() : null, Parse(output).EvidenceQuote);
    }

    [Fact]
    public void a_json_answer_inside_code_fences_is_read()
    {
        var result = ParseBody(FoundryHarness.CompletedBody($"```json\n{Output().ToJsonString()}\n```"));

        Assert.Null(result.FallbackReason);
        Assert.Equal(FoundryRiskClassifier.PromptVersion, result.ClassifierVersion);
    }

    [Theory]
    [InlineData("""{"status":"incomplete","incomplete_details":{"reason":"content_filter"}}""", "content_filter")]
    [InlineData("""{"status":"incomplete","incomplete_details":{"reason":"max_output_tokens"}}""", "incomplete_max_output_tokens")]
    [InlineData("""{"status":"incomplete"}""", "incomplete_unknown")]
    [InlineData("""{"status":"failed"}""", "status_failed")]
    [InlineData("{}", "status_unknown")]
    [InlineData("""{"status":"completed","output":[{"type":"message","content":[{"type":"refusal","refusal":"No puedo ayudar con eso."}]}]}""", "refusal")]
    [InlineData("""{"status":"completed","output":[{"type":"reasoning"}]}""", "empty_output")]
    [InlineData("""{"status":"completed","output":[{"type":"message","content":[{"type":"output_text","text":"  "}]}]}""", "empty_output")]
    public void an_answer_without_a_classification_falls_back_to_the_taxonomy(string body, string reason)
    {
        var result = ParseBody(body);

        AssertFallback(reason, result);
        Assert.Equal([new RiskCategoryAssessment("CorruptionFraud", Severities.Medium)], result.Categories);
    }

    [Theory]
    [InlineData("esto no es JSON")]
    [InlineData("""{"isAboutSubject":"quizás"}""")]
    public async Task an_output_that_is_not_the_classification_falls_back_as_invalid_output(string text)
    {
        using var harness = new FoundryHarness(_ => FoundryHarness.Completed(text));

        AssertFallback("invalid_output", await harness.Classifier.ClassifyAsync(Request, CancellationToken.None));
    }

    [Theory]
    [InlineData("""{"error":{"code":"content_filter","message":"The response was filtered."}}""")]
    [InlineData("""{"error":{"code":"invalid_request_error","innererror":{"code":"ResponsibleAIPolicyViolation"}}}""")]
    [InlineData("content_filter: the prompt was filtered")]
    public async Task an_article_rejected_by_the_content_filter_falls_back_without_pausing(string body)
    {
        using var harness = new FoundryHarness(_ => FoundryHarness.Json(HttpStatusCode.BadRequest, body));

        AssertFallback("content_filter", await harness.Classifier.ClassifyAsync(Request, CancellationToken.None));
        AssertFallback("content_filter", await harness.Classifier.ClassifyAsync(Request, CancellationToken.None));
        Assert.Equal(2, harness.Handler.Calls);
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest, "http_400")]
    [InlineData(HttpStatusCode.InternalServerError, "http_500")]
    public async Task other_http_errors_fall_back_without_pausing(HttpStatusCode status, string reason)
    {
        using var harness = new FoundryHarness(_ => FoundryHarness.Json(status, """{"error":{"code":"invalid_value"}}"""));

        AssertFallback(reason, await harness.Classifier.ClassifyAsync(Request, CancellationToken.None));
        AssertFallback(reason, await harness.Classifier.ClassifyAsync(Request, CancellationToken.None));
        Assert.Equal(2, harness.Handler.Calls);
    }

    [Theory]
    [InlineData(10, 10)]
    [InlineData(null, 30)]
    public async Task a_rate_limit_pauses_the_calls_for_the_retry_after_or_30_seconds(int? retryAfterSeconds, int pauseSeconds)
    {
        var calls = 0;
        using var harness = new FoundryHarness(_ =>
        {
            if (++calls > 1)
            {
                return FoundryHarness.Completed(Output().ToJsonString());
            }

            var response = FoundryHarness.Json(HttpStatusCode.TooManyRequests, """{"error":{"code":"429"}}""");
            if (retryAfterSeconds is { } seconds)
            {
                response.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(seconds));
            }

            return response;
        });

        AssertFallback("rate_limited", await harness.Classifier.ClassifyAsync(Request, CancellationToken.None));
        harness.Clock.Advance(TimeSpan.FromSeconds(pauseSeconds - 1));
        AssertFallback("paused_rate_limited", await harness.Classifier.ClassifyAsync(Request, CancellationToken.None));
        Assert.Equal(1, harness.Handler.Calls);

        harness.Clock.Advance(TimeSpan.FromSeconds(2));
        Assert.Null((await harness.Classifier.ClassifyAsync(Request, CancellationToken.None)).FallbackReason);
        Assert.Equal(2, harness.Handler.Calls);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.NotFound)]
    public async Task an_access_or_deployment_error_pauses_the_calls_for_five_minutes(HttpStatusCode status)
    {
        var calls = 0;
        using var harness = new FoundryHarness(_ => ++calls == 1
            ? FoundryHarness.Json(status, """{"error":{"code":"denied"}}""")
            : FoundryHarness.Completed(Output().ToJsonString()));
        var reason = $"http_{(int)status}";

        AssertFallback(reason, await harness.Classifier.ClassifyAsync(Request, CancellationToken.None));
        harness.Clock.Advance(TimeSpan.FromMinutes(4));
        AssertFallback($"paused_{reason}", await harness.Classifier.ClassifyAsync(Request, CancellationToken.None));
        Assert.Equal(1, harness.Handler.Calls);

        harness.Clock.Advance(TimeSpan.FromMinutes(1) + TimeSpan.FromSeconds(1));
        Assert.Null((await harness.Classifier.ClassifyAsync(Request, CancellationToken.None)).FallbackReason);
    }

    [Fact]
    public async Task a_credential_failure_falls_back_and_pauses_the_calls_for_five_minutes()
    {
        using var harness = new FoundryHarness(_ => FoundryHarness.Completed(Output().ToJsonString()));
        harness.Credential.Failure = new AuthenticationFailedException("DefaultAzureCredential failed to retrieve a token.");

        AssertFallback("credential", await harness.Classifier.ClassifyAsync(Request, CancellationToken.None));
        AssertFallback("paused_credential", await harness.Classifier.ClassifyAsync(Request, CancellationToken.None));
        Assert.Equal(1, harness.Credential.Calls);
        Assert.Equal(0, harness.Handler.Calls);

        harness.Credential.Failure = null;
        harness.Clock.Advance(TimeSpan.FromMinutes(5) + TimeSpan.FromSeconds(1));
        Assert.Null((await harness.Classifier.ClassifyAsync(Request, CancellationToken.None)).FallbackReason);
        Assert.Equal(1, harness.Handler.Calls);
    }

    [Fact]
    public async Task a_connection_failure_falls_back()
    {
        using var harness = new FoundryHarness(_ => throw new HttpRequestException("No such host is known."));

        AssertFallback("connection", await harness.Classifier.ClassifyAsync(Request, CancellationToken.None));
    }

    [Fact]
    public async Task a_call_that_times_out_falls_back()
    {
        using var harness = new FoundryHarness(_ => throw new TaskCanceledException("The request was canceled due to the configured timeout."));

        AssertFallback("timeout", await harness.Classifier.ClassifyAsync(Request, CancellationToken.None));
    }

    [Fact]
    public async Task a_cancellation_of_the_caller_is_not_swallowed()
    {
        using var harness = new FoundryHarness(_ => FoundryHarness.Completed(Output().ToJsonString()));
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => harness.Classifier.ClassifyAsync(Request, cancellation.Token));
        Assert.Equal(0, harness.Handler.Calls);
    }

    [Fact]
    public async Task the_token_is_reused_until_five_minutes_before_it_expires()
    {
        using var harness = new FoundryHarness(_ => FoundryHarness.Completed(Output().ToJsonString()));

        await harness.Classifier.ClassifyAsync(Request, CancellationToken.None);
        harness.Clock.Advance(TimeSpan.FromMinutes(54));
        await harness.Classifier.ClassifyAsync(Request, CancellationToken.None);
        Assert.Equal(1, harness.Credential.Calls);
        Assert.Equal("Bearer token-1", harness.Handler.LastAuthorization);

        harness.Clock.Advance(TimeSpan.FromMinutes(2));
        await harness.Classifier.ClassifyAsync(Request, CancellationToken.None);
        Assert.Equal(2, harness.Credential.Calls);
        Assert.Equal("Bearer token-2", harness.Handler.LastAuthorization);
    }

    [Fact]
    public void the_input_leaves_out_the_unknown_country_and_document_and_keeps_an_unknown_date()
    {
        var request = Request with
        {
            Subject = new ClassificationSubject("Ana Lucía Prueba Castillo", SubjectType.Person, null, " "),
            Article = Request.Article with { PublishedAt = null, Snippets = [] },
        };

        Assert.Equal(
            """{"screeningDate":"2026-11-30","subject":{"type":"Person","name":"Ana Lucía Prueba Castillo"},"article":{"title":"Fiscalía investiga a Constructora Andina por sobornos","source":"Diario Ejemplo","publishedAt":null,"url":"https://ejemplo.pe/nota","fragments":[]}}""",
            FoundryRiskClassifier.BuildInput(request));
    }

    private static JsonObject Output() => new()
    {
        ["isAboutSubject"] = true,
        ["relevance"] = 0.8,
        ["isAdverse"] = true,
        ["categories"] = new JsonArray(Category("CorruptionFraud", "Medium", "7(c)")),
        ["involvement"] = "Investigated",
        ["eventDate"] = null,
        ["summary"] = "La empresa es investigada por el pago de sobornos.",
        ["evidenceQuote"] = Snippet,
    };

    private static JsonObject Category(string code, string severity, string criterion) => new()
    {
        ["code"] = code,
        ["severity"] = severity,
        ["criterion"] = criterion,
    };

    private static RiskClassification Parse(JsonObject output) => ParseBody(FoundryHarness.CompletedBody(output.ToJsonString()));

    private static RiskClassification ParseBody(string body)
    {
        using var harness = new FoundryHarness(_ => throw new InvalidOperationException("Parse does not call the deployment."));
        return harness.Classifier.Parse(Request, body);
    }

    private static void AssertFallback(string reason, RiskClassification result)
    {
        Assert.Equal(reason, result.FallbackReason);
        Assert.Equal(TaxonomyRiskClassifier.ClassifierVersion, result.ClassifierVersion);
    }

    private static IEnumerable<JsonObject> ObjectSchemas(JsonNode? node)
    {
        if (node is JsonObject schema)
        {
            if (schema.ContainsKey("properties"))
            {
                yield return schema;
            }

            foreach (var property in schema)
            {
                foreach (var child in ObjectSchemas(property.Value))
                {
                    yield return child;
                }
            }
        }
        else if (node is JsonArray array)
        {
            foreach (var child in array.SelectMany(ObjectSchemas))
            {
                yield return child;
            }
        }
    }
}
