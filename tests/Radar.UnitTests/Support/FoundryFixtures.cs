using System.Globalization;
using System.Text.Json.Nodes;
using Radar.Contracts;
using Radar.Sources.Classification;

namespace Radar.UnitTests.Support;

/// <summary>The cases of foundry-v1 (<c>Fixtures/foundry-v1-cases.json</c>) and how a classification is compared with what each one expects.</summary>
internal static class FoundryFixtures
{
    private static readonly JsonObject Document =
        JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "foundry-v1-cases.json")))!.AsObject();

    public static string PromptVersion { get; } = Document["promptVersion"]!.GetValue<string>();

    public static IReadOnlyList<JsonObject> Cases { get; } = [.. Document["cases"]!.AsArray().Select(node => node!.AsObject())];

    public static TheoryData<string> Ids()
    {
        var ids = new TheoryData<string>();
        foreach (var @case in Cases)
        {
            ids.Add(@case["id"]!.GetValue<string>());
        }

        return ids;
    }

    public static JsonObject Case(string id) => Cases.Single(@case => @case["id"]!.GetValue<string>() == id);

    public static JsonObject Expected(JsonObject @case) => @case["expected"]!.AsObject();

    /// <summary>The request whose input for the model is the input of the case, with the taxonomy of the catalog.</summary>
    public static RiskClassificationRequest Request(JsonObject @case)
    {
        var input = @case["input"]!;
        var subject = input["subject"]!;
        var article = input["article"]!;
        var publishedAt = (string?)article["publishedAt"];
        return new()
        {
            ScreeningDate = Date(input["screeningDate"]!.GetValue<string>()),
            Subject = new ClassificationSubject(
                subject["name"]!.GetValue<string>(),
                Enum.Parse<SubjectType>(subject["type"]!.GetValue<string>()),
                (string?)subject["country"],
                (string?)subject["taxId"]),
            Article = new ClassificationArticle
            {
                Title = article["title"]!.GetValue<string>(),
                Outlet = (string?)article["source"],
                PublishedAt = publishedAt is null ? null : new DateTimeOffset(Date(publishedAt), TimeOnly.MinValue, TimeSpan.Zero),
                Url = (string?)article["url"],
                Language = "es",
                Snippets = [.. article["fragments"]!.AsArray().Select(fragment => fragment!.GetValue<string>())],
            },
            Categories = SeedTaxonomy.Categories,
        };
    }

    /// <summary>What <paramref name="actual"/> has different from <paramref name="expected"/>; fields that a case does not expect are not compared.</summary>
    public static IReadOnlyList<string> Mismatches(JsonObject expected, RiskClassification actual)
    {
        var mismatches = new List<string>();
        if (expected["isAboutSubject"] is { } about && about.GetValue<bool>() != actual.IsAboutSubject)
        {
            mismatches.Add($"isAboutSubject is {actual.IsAboutSubject}");
        }

        if (expected["relevance"] is { } relevance)
        {
            var min = relevance["min"]!.GetValue<decimal>();
            var max = relevance["max"]!.GetValue<decimal>();
            if (actual.Relevance < min || actual.Relevance > max)
            {
                mismatches.Add(string.Create(CultureInfo.InvariantCulture, $"relevance is {actual.Relevance}, not {min}-{max}"));
            }
        }

        if (expected["isAdverse"] is { } adverse && adverse.GetValue<bool>() != actual.IsAdverse)
        {
            mismatches.Add($"isAdverse is {actual.IsAdverse}");
        }

        if (expected["categories"] is JsonArray categories)
        {
            var wanted = categories
                .Select(category => Describe(category!["code"]!.GetValue<string>(), category["severity"]!.GetValue<string>(), (string?)category["criterion"]))
                .Order(StringComparer.Ordinal)
                .ToArray();
            var got = actual.Categories
                .Select(category => Describe(category.Code, category.Severity, category.Criterion))
                .Order(StringComparer.Ordinal)
                .ToArray();
            if (!wanted.SequenceEqual(got, StringComparer.Ordinal))
            {
                mismatches.Add($"categories are [{string.Join(", ", got)}], not [{string.Join(", ", wanted)}]");
            }
        }

        if (expected["involvement"] is { } involvement && !string.Equals(involvement.GetValue<string>(), actual.Involvement, StringComparison.Ordinal))
        {
            mismatches.Add($"involvement is {actual.Involvement}");
        }

        return mismatches;
    }

    private static string Describe(string code, string severity, string? criterion) => $"{code} {severity} {criterion}";

    private static DateOnly Date(string value) => DateOnly.ParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture);
}
