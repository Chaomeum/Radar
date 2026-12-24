using Radar.Api.Domain.Monitoring;

namespace Radar.Api.Monitoring;

/// <summary>Body of <c>POST /api/v1/monitoring/schedules</c> and <c>PUT /api/v1/monitoring/schedules/{id}</c>: a schedule of the client. A PUT replaces it.</summary>
/// <param name="Name">1 to 80 characters, unique inside the client (without regard to case).</param>
/// <param name="Enabled">Whether it screens periodically; true when absent on creation, the current value on replacement.</param>
/// <param name="Frequency">Daily, Weekly, Biweekly or Monthly; Weekly when absent.</param>
/// <param name="TimeOfDay"><c>HH:mm</c> (24 hours) in <paramref name="TimeZone"/>; <c>09:00</c> when absent.</param>
/// <param name="TimeZone">IANA time zone id; <c>UTC</c> when absent.</param>
/// <param name="DayOfWeek">0 (Sunday) to 6, for Weekly and Biweekly; Monday when absent.</param>
/// <param name="DayOfMonth">1 to 31, for Monthly; the 1st when absent.</param>
/// <param name="NotifyOnlyOnChanges">true: no summary when nothing changed; false (also when absent on creation): a summary is always sent, so an email always arrives when a review ends.</param>
/// <param name="NotifyEmails">Addresses that receive the summary (valid, no duplicates, at most <c>Radar:Email:MaxRecipients</c>); absent: on creation the address of the caller, on replacement the current ones.</param>
/// <param name="NotifyClientUsers">Also email the users of the client with the Client role; absent keeps the current value (false on creation).</param>
/// <param name="Scope">Which suppliers it screens; absent means every supplier on creation and keeps the current one on replacement.</param>
public sealed record MonitoringScheduleRequest(
    string? Name,
    bool? Enabled = null,
    MonitoringFrequency? Frequency = null,
    string? TimeOfDay = null,
    string? TimeZone = null,
    int? DayOfWeek = null,
    int? DayOfMonth = null,
    bool? NotifyOnlyOnChanges = null,
    IReadOnlyList<string>? NotifyEmails = null,
    bool? NotifyClientUsers = null,
    MonitoringScope? Scope = null);
