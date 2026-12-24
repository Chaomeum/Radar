using Radar.Api.Domain.Monitoring;

namespace Radar.Api.Monitoring;

/// <summary>A monitoring schedule of the client.</summary>
/// <param name="Id">Id of the schedule.</param>
/// <param name="Name">Name, unique inside the client.</param>
/// <param name="IsDefault">The one that <c>/monitoring/settings</c> reads and writes.</param>
/// <param name="Enabled">Whether it screens periodically.</param>
/// <param name="Frequency">Daily, Weekly, Biweekly or Monthly.</param>
/// <param name="TimeOfDay"><c>HH:mm</c> in <paramref name="TimeZone"/>.</param>
/// <param name="TimeZone">IANA time zone id.</param>
/// <param name="DayOfWeek">0 (Sunday) to 6, for Weekly and Biweekly.</param>
/// <param name="DayOfMonth">1 to 31, for Monthly.</param>
/// <param name="NotifyOnlyOnChanges">true: no summary when nothing changed; false: a summary (and an email) is sent after every review.</param>
/// <param name="NotifyEmails">Addresses that receive the summary by email.</param>
/// <param name="NotifyClientUsers">Whether the Client users of the client are also emailed.</param>
/// <param name="Scope">Which suppliers it screens.</param>
/// <param name="ScopeLabel">The scope in words, in Spanish.</param>
/// <param name="SuppliersInScope">Active suppliers the scope selects today.</param>
/// <param name="EmailEnabled">Whether this Radar installation can send email at all.</param>
/// <param name="EmailStatus"><c>Ready</c>, <c>NoRecipients</c>, <c>FileProvider</c>, <c>NotEnabled</c>, <c>UnknownProvider</c>, <c>MissingFromAddress</c>, <c>MissingApiKey</c> or <c>MissingPortalBaseUrl</c>: why email is or is not sent.</param>
/// <param name="EmailMissingSettings">Environment-variable names that are missing (never their values).</param>
/// <param name="NextRunAt">When the next review starts; null while disabled.</param>
/// <param name="LastRunAt">When the last review started; null if none did.</param>
/// <param name="CreatedAt">When it was created.</param>
/// <param name="UpdatedAt">When it last changed.</param>
public sealed record MonitoringScheduleView(
    Guid Id,
    string Name,
    bool IsDefault,
    bool Enabled,
    MonitoringFrequency Frequency,
    string TimeOfDay,
    string TimeZone,
    int DayOfWeek,
    int DayOfMonth,
    bool NotifyOnlyOnChanges,
    IReadOnlyList<string> NotifyEmails,
    bool NotifyClientUsers,
    MonitoringScope Scope,
    string ScopeLabel,
    int SuppliersInScope,
    bool EmailEnabled,
    string EmailStatus,
    IReadOnlyList<string> EmailMissingSettings,
    DateTimeOffset? NextRunAt,
    DateTimeOffset? LastRunAt,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);
