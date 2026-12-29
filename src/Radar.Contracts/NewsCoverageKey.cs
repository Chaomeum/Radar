using System.Security.Cryptography;
using System.Text.Json;

namespace Radar.Contracts;

/// <summary>
/// Identifies the catalog inputs of an AM search across the API and the worker.
/// Bump the version when implicit news defaults or their interpretation change.
/// </summary>
public static class NewsCoverageKey
{
    public static string Compute(JsonElement? settings, IReadOnlyList<RiskCategoryDescriptor> taxonomy)
    {
        ArgumentNullException.ThrowIfNull(taxonomy);
        // Normalize the JSON as it travels through the outbox. Keep array order and
        // duplicate properties, which can affect the worker's choice of a value.
        var properties = settings is { ValueKind: JsonValueKind.Object } root
            ? root.EnumerateObject().OrderBy(p => p.Name, StringComparer.Ordinal).Select(p => new { p.Name, p.Value })
            : null;
        var bytes = JsonSerializer.SerializeToUtf8Bytes(new { version = 1, properties, taxonomy }, ContractJson.Options);
        return Convert.ToHexStringLower(SHA256.HashData(bytes));
    }
}
