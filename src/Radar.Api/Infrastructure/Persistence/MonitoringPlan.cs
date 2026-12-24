using Radar.Api.Domain.Monitoring;

namespace Radar.Api.Infrastructure.Persistence;

/// <summary>
/// One monitoring schedule of a client (tenant): what to screen (its scope), how often, and who is told when it ends. A client has several, for
/// example a weekly one for the critical suppliers and a monthly one for the rest. Table <c>monitoring_schedules</c>.
/// </summary>
public sealed class MonitoringPlan
{
    public Guid Id { get; set; }

    public Guid TenantId { get; set; }

    /// <summary>The application that saved the schedule: its sources create the screenings and its webhook receives the events.</summary>
    public Guid ApplicationId { get; set; }

    /// <summary>Unique by tenant (1 to 80 characters).</summary>
    public required string Name { get; set; }

    /// <summary>The one that <c>/monitoring/settings</c> (the single configuration of API v1) reads and writes.</summary>
    public bool IsDefault { get; set; }

    public bool IsEnabled { get; set; }

    public MonitoringFrequency Frequency { get; set; }

    /// <summary><c>HH:mm</c> in <see cref="TimeZone"/>.</summary>
    public required string TimeOfDay { get; set; }

    /// <summary>IANA time zone id.</summary>
    public required string TimeZone { get; set; }

    /// <summary>Day of the week for the weekly and biweekly frequencies (0 = Sunday).</summary>
    public int DayOfWeek { get; set; }

    /// <summary>Day of the month (1 to 31) for the monthly frequency.</summary>
    public int DayOfMonth { get; set; }

    /// <summary>Notify only when something changed; off, a run without changes also sends its summary.</summary>
    public bool NotifyOnlyOnChanges { get; set; }

    /// <summary>Addresses that receive the summary by email, separated by <c>;</c>.</summary>
    public string? NotifyEmails { get; set; }

    public bool NotifyClientUsers { get; set; }

    /// <summary>Screens every active supplier; off, <see cref="ScopeFilter"/> says which.</summary>
    public bool ScopeAll { get; set; } = true;

    /// <summary>Versioned JSON of the filters (<see cref="Monitoring.MonitoringScope"/>); null when <see cref="ScopeAll"/>.</summary>
    public string? ScopeFilter { get; set; }

    public DateTimeOffset? NextRunAt { get; set; }

    public DateTimeOffset? LastRunAt { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    /// <summary>Set when the schedule was deleted. It stays for the history of its runs and the query filter hides it.</summary>
    public DateTimeOffset? DeletedAt { get; set; }
}
