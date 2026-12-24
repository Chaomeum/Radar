using System.Globalization;
using System.Text.Json;

namespace Radar.Contracts;

/// <summary>Read-only view of the <c>sources.settings</c> JSON, with a default for every missing value.</summary>
public sealed class SourceSettings
{
    private readonly JsonElement? _root;

    private SourceSettings(JsonElement? root) => _root = root;

    public static SourceSettings Empty { get; } = new(null);

    public static SourceSettings From(JsonElement? settings) =>
        settings is { ValueKind: JsonValueKind.Object } value ? new SourceSettings(value.Clone()) : Empty;

    public static SourceSettings Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        return From(document.RootElement);
    }

    public string GetString(string name, string defaultValue) => GetStringOrNull(name) ?? defaultValue;

    public string? GetStringOrNull(string name) =>
        TryGet(name, out var value) && value.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(value.GetString())
            ? value.GetString()
            : null;

    public int GetInt(string name, int defaultValue) =>
        TryGet(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number)
            ? number
            : defaultValue;

    public decimal GetDecimal(string name, decimal defaultValue)
    {
        if (!TryGet(name, out var value))
        {
            return defaultValue;
        }

        return value.ValueKind switch
        {
            JsonValueKind.Number when value.TryGetDecimal(out var number) => number,
            JsonValueKind.String when decimal.TryParse(value.GetString(), NumberStyles.Number, CultureInfo.InvariantCulture, out var parsed) => parsed,
            _ => defaultValue,
        };
    }

    public bool GetBool(string name, bool defaultValue) =>
        TryGet(name, out var value) && value.ValueKind is JsonValueKind.True or JsonValueKind.False
            ? value.GetBoolean()
            : defaultValue;

    /// <summary>Deserializes an object or array setting; returns the default when it is missing.</summary>
    public T? GetObject<T>(string name) =>
        TryGet(name, out var value) && value.ValueKind is JsonValueKind.Object or JsonValueKind.Array
            ? value.Deserialize<T>(ContractJson.Options)
            : default;

    /// <summary>Stable text of every setting except those in <paramref name="ignoring"/>, to key a cache by what a download depends on.</summary>
    public string Fingerprint(params string[] ignoring)
    {
        ArgumentNullException.ThrowIfNull(ignoring);
        if (_root is not { } root)
        {
            return string.Empty;
        }

        return string.Join(
            '\n',
            root.EnumerateObject()
                .Where(property => property.Value.ValueKind != JsonValueKind.Null && !ignoring.Contains(property.Name, StringComparer.OrdinalIgnoreCase))
                .OrderBy(property => property.Name, StringComparer.OrdinalIgnoreCase)
                .Select(property => $"{property.Name.ToLowerInvariant()}={property.Value.GetRawText()}"));
    }

    private bool TryGet(string name, out JsonElement value)
    {
        if (_root is { } root)
        {
            foreach (var property in root.EnumerateObject())
            {
                if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase) && property.Value.ValueKind != JsonValueKind.Null)
                {
                    value = property.Value;
                    return true;
                }
            }
        }

        value = default;
        return false;
    }
}
