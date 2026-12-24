using System.Diagnostics.Metrics;

namespace Radar.Api.Infrastructure.Security;

/// <summary>Failed API-key authentications. The meter name starts with <c>ForensicHub.</c>, so the chassis exports it.</summary>
public static class ApiKeyMetrics
{
    /// <summary>The name of the meter.</summary>
    public const string MeterName = "ForensicHub.Radar.ApiKeys";

    private static readonly Meter Meter = new(MeterName);

    private static readonly Counter<long> Failures = Meter.CreateCounter<long>(
        "radar.auth.api_key.failures",
        description: "Requests rejected because of their API key; tag reason: unknown, revoked, expired or malformed.");

    /// <summary>Counts a rejected key.</summary>
    /// <param name="reason">One of <c>unknown</c>, <c>revoked</c>, <c>expired</c>, <c>malformed</c>.</param>
    public static void Failed(string reason) => Failures.Add(1, new KeyValuePair<string, object?>("reason", reason));
}
