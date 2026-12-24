using Radar.Api.Domain.Monitoring;

namespace Radar.Api.Monitoring;

/// <summary>The monitoring settings of the client.</summary>
/// <param name="Enabled">Whether the suppliers are screened periodically.</param>
/// <param name="Frequency">Daily, Weekly, Biweekly or Monthly.</param>
/// <param name="TimeOfDay"><c>HH:mm</c> in <paramref name="TimeZone"/>.</param>
/// <param name="TimeZone">IANA time zone id.</param>
/// <param name="DayOfWeek">0 (Sunday) to 6, for Weekly and Biweekly.</param>
/// <param name="DayOfMonth">1 to 31, for Monthly.</param>
/// <param name="NotifyOnlyOnChanges">true: no summary when nothing changed.</param>
/// <param name="NotifyEmails">Addresses that receive the summary by email.</param>
/// <param name="NotifyClientUsers">Whether the Client users of the client are also emailed.</param>
/// <param name="EmailEnabled">Whether this Radar installation can send email at all (<c>Radar:Email</c> configured).</param>
/// <param name="EmailStatus"><c>Ready</c>, <c>NoRecipients</c>, <c>FileProvider</c>, <c>NotEnabled</c>, <c>UnknownProvider</c>, <c>MissingFromAddress</c>, <c>MissingApiKey</c> or <c>MissingPortalBaseUrl</c>: why email is or is not sent.</param>
/// <param name="EmailMissingSettings">Environment-variable names that are missing (never their values).</param>
/// <param name="NextRunAt">When the next run starts; null while disabled.</param>
/// <param name="LastRunAt">When the last run started; null if none did.</param>
/// <param name="UpdatedAt">When the settings last changed; null if they were never saved.</param>
public sealed record MonitoringSettingsView(
    bool Enabled,
    MonitoringFrequency Frequency,
    string TimeOfDay,
    string TimeZone,
    int DayOfWeek,
    int DayOfMonth,
    bool NotifyOnlyOnChanges,
    IReadOnlyList<string> NotifyEmails,
    bool NotifyClientUsers,
    bool EmailEnabled,
    DateTimeOffset? NextRunAt,
    DateTimeOffset? LastRunAt,
    DateTimeOffset? UpdatedAt,
    string EmailStatus,
    IReadOnlyList<string> EmailMissingSettings);
