using Radar.Api.Domain.Monitoring;

namespace Radar.Api.Monitoring;

/// <summary>Body of <c>PUT /api/v1/monitoring/settings</c>: it replaces the settings of the client.</summary>
/// <param name="Enabled">Whether the suppliers are screened periodically.</param>
/// <param name="Frequency">Daily, Weekly, Biweekly or Monthly.</param>
/// <param name="TimeOfDay"><c>HH:mm</c> (24 hours) in <paramref name="TimeZone"/>.</param>
/// <param name="TimeZone">IANA time zone id; <c>UTC</c> when absent.</param>
/// <param name="DayOfWeek">0 (Sunday) to 6, for Weekly and Biweekly; Monday when absent.</param>
/// <param name="DayOfMonth">1 to 31, for Monthly; shorter months use their last day. The 1st when absent.</param>
/// <param name="NotifyOnlyOnChanges">true: no summary when nothing changed; false: a summary is always sent.</param>
/// <param name="NotifyEmails">Addresses that also receive the summary by email (valid, no duplicates, at most <c>Radar:Email:MaxRecipients</c>); omitted keeps the current ones.</param>
/// <param name="NotifyClientUsers">Also email the users of the client with the Client role; omitted keeps the current value.</param>
public sealed record MonitoringSettingsRequest(
    bool Enabled,
    MonitoringFrequency? Frequency,
    string? TimeOfDay,
    string? TimeZone,
    int? DayOfWeek,
    int? DayOfMonth,
    bool NotifyOnlyOnChanges,
    IReadOnlyList<string>? NotifyEmails = null,
    bool? NotifyClientUsers = null);
