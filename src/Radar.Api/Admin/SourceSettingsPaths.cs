using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Radar.Api.Admin;

/// <summary>
/// Addresses the leaves of a source's <c>settings</c> by path: <c>a.b</c> for an object member and <c>items[0]</c> for an
/// array element. The path of a leaf is what the endpoint routes and the change history call its key.
/// </summary>
public static partial class SourceSettingsPaths
{
    /// <summary>Every scalar leaf of the settings with its path.</summary>
    /// <param name="root">The settings.</param>
    public static IEnumerable<KeyValuePair<string, JsonValue>> Leaves(JsonNode? root)
    {
        var leaves = new List<KeyValuePair<string, JsonValue>>();
        Collect(root, string.Empty, leaves);
        return leaves;
    }

    /// <summary>The name of the member a path ends in, without array indexes.</summary>
    /// <param name="path">A path from <see cref="Leaves"/>.</param>
    public static string LastKey(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        var trimmed = Index().Replace(path, string.Empty);
        return trimmed[(trimmed.LastIndexOf('.') + 1)..];
    }

    /// <summary>Replaces the string at a path.</summary>
    /// <param name="root">The settings; changed in place.</param>
    /// <param name="path">A path from <see cref="Leaves"/>.</param>
    /// <param name="value">The new value.</param>
    /// <returns>Whether the path pointed at an existing string leaf.</returns>
    public static bool TrySetString(JsonNode? root, string path, string value)
    {
        ArgumentNullException.ThrowIfNull(path);
        var tokens = Token().Matches(path).Select(match => match.Value).ToList();
        if (tokens.Count == 0 || string.Join(string.Empty, tokens) != path.Replace(".", string.Empty, StringComparison.Ordinal))
        {
            return false;
        }

        var node = root;
        for (var position = 0; position < tokens.Count; position++)
        {
            var last = position == tokens.Count - 1;
            var token = tokens[position];
            if (token.StartsWith('[') && node is JsonArray array && int.TryParse(token.AsSpan(1, token.Length - 2), out var index) && index >= 0 && index < array.Count)
            {
                if (last)
                {
                    return Replace(array[index], () => array[index] = value);
                }

                node = array[index];
            }
            else if (!token.StartsWith('[') && node is JsonObject target && target.ContainsKey(token))
            {
                if (last)
                {
                    return Replace(target[token], () => target[token] = value);
                }

                node = target[token];
            }
            else
            {
                return false;
            }
        }

        return false;
    }

    private static bool Replace(JsonNode? current, Action replace)
    {
        if (current is not JsonValue leaf || !leaf.TryGetValue<string>(out _))
        {
            return false;
        }

        replace();
        return true;
    }

    private static void Collect(JsonNode? node, string path, List<KeyValuePair<string, JsonValue>> leaves)
    {
        switch (node)
        {
            case JsonObject target:
                foreach (var (key, value) in target)
                {
                    Collect(value, path.Length == 0 ? key : $"{path}.{key}", leaves);
                }

                break;
            case JsonArray array:
                for (var index = 0; index < array.Count; index++)
                {
                    Collect(array[index], $"{path}[{index}]", leaves);
                }

                break;
            case JsonValue leaf:
                leaves.Add(KeyValuePair.Create(path, leaf));
                break;
        }
    }

    [GeneratedRegex(@"\[\d+\]")]
    private static partial Regex Index();

    [GeneratedRegex(@"\[\d+\]|[^.\[\]]+")]
    private static partial Regex Token();
}
