using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using FvIntegrityAi.Chassis.Errors;
using Radar.Contracts;

namespace Radar.Api.Admin;

/// <summary>
/// The rules for the <c>settings</c> of a source: URLs may only point at hosts the source already uses (or that the
/// operator allows in <c>Radar:Sources:AllowedHosts</c>) and never at private addresses, and secrets and identifiers (user names, client ids) are never returned.
/// </summary>
public static partial class SourceSettingsRules
{
    /// <summary>What a secret is shown as.</summary>
    public const string Mask = "********";

    /// <summary>
    /// Validates <paramref name="incoming"/> against the stored settings and returns what must be stored: a secret sent back
    /// as <see cref="Mask"/> keeps its stored value.
    /// </summary>
    /// <param name="incoming">The settings the administrator sent.</param>
    /// <param name="stored">The settings now stored, as JSON.</param>
    /// <param name="allowedHosts">Extra hosts the operator allows for every source.</param>
    public static string Apply(JsonElement incoming, string? stored, IEnumerable<string> allowedHosts)
    {
        ArgumentNullException.ThrowIfNull(allowedHosts);
        var current = Parse(stored);
        var allowed = AllowedHosts(current, allowedHosts);
        var next = JsonNode.Parse(incoming.GetRawText()) ?? new JsonObject();
        Walk(next, current, allowed);
        return next.ToJsonString();
    }

    /// <summary>
    /// Validates the new address of one key against the stored settings, with the same rules as <see cref="Apply"/>, and refuses an empty one.
    /// </summary>
    /// <param name="key">Path of the key, only used in the error.</param>
    /// <param name="url">The address to store.</param>
    /// <param name="stored">The settings now stored, as JSON.</param>
    /// <param name="allowedHosts">Extra hosts the operator allows for every source.</param>
    public static void ValidateAddress(string key, string? url, string? stored, IEnumerable<string> allowedHosts)
    {
        ArgumentNullException.ThrowIfNull(allowedHosts);
        if (string.IsNullOrWhiteSpace(url))
        {
            throw CommonExceptions.InvalidField("url", "Required: provide an http or https address.");
        }

        EnsureAllowed("url", key, url, AllowedHosts(Parse(stored), allowedHosts));
    }

    /// <summary>The address keys of the settings: string values that are http(s) URLs or whose key ends in <c>Url</c>, never a secret.</summary>
    /// <param name="settings">The settings, as stored.</param>
    /// <returns>Each key as a path (<c>a.b</c>, <c>items[0].u</c>) with its value.</returns>
    public static IReadOnlyList<KeyValuePair<string, string>> Addresses(JsonElement settings) =>
        [.. SourceSettingsPaths.Leaves(JsonNode.Parse(settings.GetRawText()))
            .Select(leaf => leaf.Value.TryGetValue<string>(out var text) ? KeyValuePair.Create(leaf.Key, text) : default)
            .Where(leaf => leaf.Key is not null && IsAddress(leaf.Key, leaf.Value))];

    /// <summary>Whether a leaf of the settings is an address: a key ending in <c>Url</c> or an http(s) value, and not a secret.</summary>
    /// <param name="path">Path of the key.</param>
    /// <param name="value">Its string value.</param>
    public static bool IsAddress(string path, string value)
    {
        var key = SourceSettingsPaths.LastKey(path);
        return !IsSecret(key) && (key.EndsWith("Url", StringComparison.OrdinalIgnoreCase) || IsHttpUrl(value));
    }

    /// <summary>Whether the last key of a path holds a secret or an identifier, whose value is never shown nor logged.</summary>
    /// <param name="path">Path of the key.</param>
    public static bool IsSensitivePath(string path) => IsSecret(SourceSettingsPaths.LastKey(path));

    /// <summary>The settings with every secret and identifier replaced by <see cref="Mask"/>.</summary>
    public static JsonElement Redact(JsonElement settings)
    {
        var node = JsonNode.Parse(settings.GetRawText());
        RedactNode(node);
        return JsonSerializer.SerializeToElement(node);
    }

    private static void Walk(JsonNode? node, JsonNode? existing, HashSet<string> allowed)
    {
        switch (node)
        {
            case JsonObject target:
                foreach (var (key, value) in target.ToList())
                {
                    var before = (existing as JsonObject)?[key];
                    if (value is JsonValue leaf && leaf.TryGetValue<string>(out var text))
                    {
                        if (IsSecret(key) && text == Mask)
                        {
                            target[key] = before?.DeepClone();
                        }
                        else if (key.EndsWith("Url", StringComparison.OrdinalIgnoreCase) || IsHttpUrl(text))
                        {
                            EnsureAllowed("settings", key, text, allowed);
                        }
                    }
                    else
                    {
                        Walk(value, before, allowed);
                    }
                }

                break;
            case JsonArray array:
                for (var index = 0; index < array.Count; index++)
                {
                    Walk(array[index], (existing as JsonArray) is { } stored && index < stored.Count ? stored[index] : null, allowed);
                }

                break;
        }
    }

    private static HashSet<string> AllowedHosts(JsonNode? current, IEnumerable<string> extra)
    {
        var allowed = new HashSet<string>(extra.Select(host => host.Trim()), StringComparer.OrdinalIgnoreCase);
        foreach (var url in Urls(current))
        {
            if (TryHost(url, out var host))
            {
                allowed.Add(host);
            }
        }

        return allowed;
    }

    private static void EnsureAllowed(string field, string key, string value, HashSet<string> allowed)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return;
        }

        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri)
            || uri.Scheme is not ("http" or "https")
            || uri.UserInfo.Length > 0)
        {
            throw CommonExceptions.InvalidField(field, $"'{key}' must be an http or https URL without user name or password.");
        }

        var host = uri.IdnHost;
        if (IPAddress.TryParse(host.Trim('[', ']'), out var address) && !PublicAddressPolicy.IsPublic(address))
        {
            throw CommonExceptions.InvalidField(field, $"'{key}' points to an address that is not public.");
        }

        if (!allowed.Contains(host))
        {
            throw CommonExceptions.InvalidField(field, $"'{key}' uses host '{host}', which is not allowed for this source. Add it to Radar:Sources:AllowedHosts if it is legitimate.");
        }
    }

    private static void RedactNode(JsonNode? node)
    {
        switch (node)
        {
            case JsonObject target:
                foreach (var (key, value) in target.ToList())
                {
                    if (IsSecret(key) && value is JsonValue leaf && leaf.TryGetValue<string>(out var text) && text.Length > 0)
                    {
                        target[key] = Mask;
                    }
                    else
                    {
                        RedactNode(value);
                    }
                }

                break;
            case JsonArray array:
                foreach (var item in array)
                {
                    RedactNode(item);
                }

                break;
        }
    }

    private static IEnumerable<string> Urls(JsonNode? node)
    {
        switch (node)
        {
            case JsonObject target:
                foreach (var (_, value) in target)
                {
                    foreach (var url in Urls(value))
                    {
                        yield return url;
                    }
                }

                break;
            case JsonArray array:
                foreach (var item in array)
                {
                    foreach (var url in Urls(item))
                    {
                        yield return url;
                    }
                }

                break;
            case JsonValue leaf when leaf.TryGetValue<string>(out var text) && IsHttpUrl(text):
                yield return text;
                break;
        }
    }

    private static bool TryHost(string url, out string host)
    {
        var ok = Uri.TryCreate(url, UriKind.Absolute, out var uri);
        host = ok ? uri!.IdnHost : string.Empty;
        return ok;
    }

    private static bool IsHttpUrl(string value) =>
        value.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || value.StartsWith("https://", StringComparison.OrdinalIgnoreCase);

    private static bool IsSecret(string key) => (SecretKey().IsMatch(key) && !key.EndsWith("Url", StringComparison.OrdinalIgnoreCase)) || IdentifierKey().IsMatch(key);

    private static JsonNode? Parse(string? json) =>
        string.IsNullOrWhiteSpace(json) ? null : JsonNode.Parse(json);

    [GeneratedRegex("^(username|user|client[-_]?id|login)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex IdentifierKey();

    [GeneratedRegex("password|secret|token|api[-_]?key|credential|authorization", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SecretKey();
}
