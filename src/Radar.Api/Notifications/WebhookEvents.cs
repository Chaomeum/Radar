using System.Text.Json;
using System.Text.Json.Serialization;
using Radar.Api.Domain.Screening;
using Radar.Api.Infrastructure.Persistence;
using Radar.Api.Screening;
using Radar.Contracts;

namespace Radar.Api.Notifications;

/// <summary>The events Radar notifies and how their bodies are written.</summary>
public static class WebhookEvents
{
    /// <summary>The version of the body of every event.</summary>
    public const int CurrentVersion = 1;

    /// <summary>Every search ended and none was cancelled or expired (some may have failed: see <c>data.status</c>).</summary>
    public const string ScreeningCompleted = "screening.completed";

    /// <summary>The user cancelled the screening: at least one search was stopped before the source answered.</summary>
    public const string ScreeningCancelled = "screening.cancelled";

    /// <summary>No cancellation, but at least one search got no answer in time.</summary>
    public const string ScreeningExpired = "screening.expired";

    /// <summary>The event type of a screening from how its searches ended: cancelled wins over expired, and expired over completed.</summary>
    /// <param name="errorCodes">The <c>ErrorCode</c> of every search that ended with one.</param>
    /// <returns>The event type.</returns>
    public static string TypeFor(IEnumerable<string?> errorCodes)
    {
        ArgumentNullException.ThrowIfNull(errorCodes);
        var codes = errorCodes.ToList();
        if (codes.Contains(SearchErrorCodes.Cancelled))
        {
            return ScreeningCancelled;
        }

        return codes.Contains(SearchErrorCodes.Expired) ? ScreeningExpired : ScreeningCompleted;
    }

    /// <summary>camelCase and enums as text, like the responses of the API.</summary>
    public static JsonSerializerOptions Options { get; } = CreateOptions();

    public static string Serialize(WebhookEvent webhookEvent) => JsonSerializer.Serialize(webhookEvent, Options);

    /// <summary>Writes any body (for example the events of monitoring) with the same options.</summary>
    public static string Serialize(object value) => JsonSerializer.Serialize(value, value.GetType(), Options);

    private static JsonSerializerOptions CreateOptions()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        options.Converters.Add(new JsonStringEnumConverter());
        options.MakeReadOnly(populateMissingResolver: true);
        return options;
    }
}
