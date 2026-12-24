using System.Text.Json;

namespace Radar.Sources;

/// <summary>Reading of optional text properties of the JSON documents the sources return.</summary>
internal static class JsonElementExtensions
{
    /// <summary>
    /// The trimmed value of a string property, or <c>null</c> when the element is not an object, the property is missing,
    /// is not a string, or is blank.
    /// </summary>
    /// <param name="element">The JSON object.</param>
    /// <param name="name">The property name.</param>
    public static string? TextOrNull(this JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object
        && element.TryGetProperty(name, out var value)
        && value.ValueKind == JsonValueKind.String
        && value.GetString()?.Trim() is { Length: > 0 } text
            ? text
            : null;

    /// <summary>
    /// Like <see cref="TextOrNull"/>, but a number, boolean or any other non-null scalar is returned as its JSON text.
    /// </summary>
    /// <param name="element">The JSON object.</param>
    /// <param name="name">The property name.</param>
    public static string? ScalarTextOrNull(this JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object
        && element.TryGetProperty(name, out var value)
        && value.ValueKind != JsonValueKind.Null
        && (value.ValueKind == JsonValueKind.String ? value.GetString() : value.ToString())?.Trim() is { Length: > 0 } text
            ? text
            : null;
}
