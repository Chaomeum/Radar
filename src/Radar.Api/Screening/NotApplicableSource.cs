using System.Text.Json;

namespace Radar.Api.Screening;

/// <summary>A source the tenant chose that was not queried because it does not apply to the subject.</summary>
/// <param name="Source">Code of the source.</param>
/// <param name="Reason">Why it does not apply: SubjectTypeNotSupported (another type of subject) or CountryMismatch (another country).</param>
public sealed record NotApplicableSource(string Source, string Reason)
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    /// <summary>The compact JSON kept on the screening.</summary>
    public static string ToJson(IReadOnlyList<NotApplicableSource> sources) => JsonSerializer.Serialize(sources, Options);

    /// <summary>The list kept on the screening, or null when nothing was recorded.</summary>
    public static IReadOnlyList<NotApplicableSource>? FromJson(string? json) =>
        string.IsNullOrWhiteSpace(json) ? null : JsonSerializer.Deserialize<List<NotApplicableSource>>(json, Options);
}
