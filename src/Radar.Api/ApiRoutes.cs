namespace Radar.Api;

/// <summary>The single place that knows how a versioned route starts, so no link or message hard-codes the API version.</summary>
public static class ApiRoutes
{
    /// <summary>The version links use when there is no request to take it from (webhooks, stored results).</summary>
    public const string DefaultVersion = "1";

    /// <summary>The start of every route of a version.</summary>
    /// <param name="version">The API version, such as <c>1</c>.</param>
    /// <returns>For example <c>/api/v1</c>.</returns>
    public static string Prefix(string? version = null) => $"/api/v{(string.IsNullOrWhiteSpace(version) ? DefaultVersion : version)}";
}
