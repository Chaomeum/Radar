using System.Text.Json;

namespace Radar.Api.Domain.Screening;

/// <summary>News searches are samples. A missing story is never evidence that it was resolved.</summary>
public static class NewsCoverage
{
    public const string SourceCode = "AM";

    /// <summary>Unknown, malformed or truncated historical results require another search.</summary>
    public static bool CanReuse(string? payload, string expectedKey)
    {
        if (string.IsNullOrWhiteSpace(payload) || string.IsNullOrWhiteSpace(expectedKey))
        {
            return false;
        }

        try
        {
            using var document = JsonDocument.Parse(payload);
            var root = document.RootElement;
            return root.ValueKind == JsonValueKind.Object &&
                root.TryGetProperty("coverageKey", out var key) && key.ValueKind == JsonValueKind.String &&
                key.ValueEquals(expectedKey) && !IsLimited(root) &&
                root.TryGetProperty("isPartial", out var partial) && partial.ValueKind == JsonValueKind.False;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    /// <summary>Stored results may have only the aggregate flag or only individual counters.</summary>
    public static bool IsLimited(JsonElement payload) =>
        payload.ValueKind == JsonValueKind.Object &&
        ((payload.TryGetProperty("limitReached", out var flag) && flag.ValueKind == JsonValueKind.True) ||
         PositiveNumber(payload, "beyondArticleLimit") is not null ||
         PositiveNumber(payload, "beyondClassificationLimit") is not null ||
         PositiveNumber(payload, "beyondFindingLimit") is not null);

    /// <summary>Never substitute today's catalog defaults for missing historical settings.</summary>
    public static int? LookbackDays(JsonElement payload) =>
        payload.ValueKind == JsonValueKind.Object && payload.TryGetProperty("settings", out var settings)
            ? PositiveNumber(settings, "lookbackDays")
            : null;

    private static int? PositiveNumber(JsonElement obj, string name) =>
        obj.ValueKind == JsonValueKind.Object && obj.TryGetProperty(name, out var value) &&
        value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number) && number > 0
            ? number
            : null;
}
