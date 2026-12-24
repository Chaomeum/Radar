using System.Text.Json;
using System.Text.RegularExpressions;
using FvIntegrityAi.Chassis.Errors;
using Radar.Api.Notifications;

namespace Radar.Api.Admin;

/// <summary>Validation of what an EY administrator sends; every rule answers in English with the field that failed.</summary>
internal static partial class AdminRules
{
    public const int MaxNameLength = 200;
    public const int MaxUrlLength = 2000;
    public const int MaxDescriptionLength = 1000;

    public const int MaxApplicationDescriptionLength = 500;
    public const int MaxSettingsLength = 16_000;
    public const int MaxCacheTtlHours = 8760;
    public const int MinTimeoutSeconds = 5;
    public const int MaxTimeoutSeconds = 3600;
    public const int MaxConcurrency = 64;

    /// <summary>The code of a tenant or an application, lowercased.</summary>
    public static string Code(string? value, string field)
    {
        var code = value?.Trim().ToLowerInvariant();
        if (code is null || !CodePattern().IsMatch(code))
        {
            throw CommonExceptions.InvalidField(field, "Must be 2 to 50 characters: lowercase letters, digits and hyphens, not starting with a hyphen.");
        }

        return code;
    }

    /// <summary>A list of codes without repetitions; null is not accepted, empty is.</summary>
    public static IReadOnlyList<string> Codes(IReadOnlyList<string>? values, string field)
    {
        if (values is null)
        {
            throw CommonExceptions.InvalidField(field, "Required: provide the list of codes (it may be empty).");
        }

        return [.. values.Select(value => Code(value, field)).Distinct(StringComparer.Ordinal)];
    }

    /// <summary>A name of 2 to 200 characters.</summary>
    public static string Name(string? value, string field)
    {
        var name = value?.Trim();
        if (name is null || name.Length < 2 || name.Length > MaxNameLength)
        {
            throw CommonExceptions.InvalidField(field, $"Must be between 2 and {MaxNameLength} characters.");
        }

        return name;
    }

    /// <summary>The client id of an app registration of Entra ID, as Radar compares it; empty means none.</summary>
    public static string? EntraAppId(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        return Guid.TryParse(value.Trim(), out var id) && id != Guid.Empty
            ? id.ToString("D")
            : throw CommonExceptions.InvalidField("entraAppId", "Must be the client id (GUID) of the app registration.");
    }

    /// <summary>The URL that receives the webhooks; empty means none.</summary>
    /// <param name="value">What the administrator sent.</param>
    /// <param name="allowLocalReceivers">Whether <c>http</c> to the machine itself is allowed (development only).</param>
    /// <returns>The normalized URL, or <see langword="null"/>.</returns>
    public static string? WebhookUrl(string? value, bool allowLocalReceivers = false)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var text = value.Trim();
        if (text.Length > MaxUrlLength || !Uri.TryCreate(text, UriKind.Absolute, out var uri))
        {
            throw CommonExceptions.InvalidField("webhookUrl", $"Must be an absolute URL of up to {MaxUrlLength} characters.");
        }

        return WebhookUrls.IsAllowed(uri, allowLocalReceivers)
            ? uri.AbsoluteUri
            : throw CommonExceptions.InvalidField("webhookUrl", "Must use https to a public host (not a private, loopback or link-local IP) and carry no user name or password.");
    }

    /// <summary>The name of the secret that signs the webhooks; empty means none.</summary>
    public static string? SecretRef(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var reference = value.Trim();
        return SecretRefPattern().IsMatch(reference)
            ? reference
            : throw CommonExceptions.InvalidField("webhookSecretRef", "Must be up to 100 letters, digits, hyphens or underscores: it is the name of the secret, not the secret.");
    }

    /// <summary>The description of a source for the catalog.</summary>
    public static string Description(string value)
    {
        var description = value.Trim();
        return description.Length is > 0 and <= MaxDescriptionLength
            ? description
            : throw CommonExceptions.InvalidField("description", $"Must be between 1 and {MaxDescriptionLength} characters.");
    }

    /// <summary>The short description of an application: empty clears it.</summary>
    public static string? ApplicationDescription(string? value)
    {
        var description = value?.Trim();
        if (string.IsNullOrEmpty(description))
        {
            return null;
        }

        return description.Length <= MaxApplicationDescriptionLength
            ? description
            : throw CommonExceptions.InvalidField("description", $"Must be at most {MaxApplicationDescriptionLength} characters.");
    }

    /// <summary>A number inside its range.</summary>
    public static int Range(int value, int min, int max, string field) =>
        value >= min && value <= max
            ? value
            : throw CommonExceptions.InvalidField(field, $"Must be between {min} and {max}.");

    /// <summary>The settings of a source as stored: a JSON object.</summary>
    public static string Settings(JsonElement value)
    {
        if (value.ValueKind != JsonValueKind.Object)
        {
            throw CommonExceptions.InvalidField("settings", "Must be a JSON object.");
        }

        var text = value.GetRawText();
        return text.Length <= MaxSettingsLength
            ? text
            : throw CommonExceptions.InvalidField("settings", $"Must be up to {MaxSettingsLength} characters.");
    }

    [GeneratedRegex("^[a-z0-9][a-z0-9-]{1,49}$", RegexOptions.CultureInvariant)]
    private static partial Regex CodePattern();

    [GeneratedRegex("^[A-Za-z0-9_-]{1,100}$", RegexOptions.CultureInvariant)]
    private static partial Regex SecretRefPattern();
}
