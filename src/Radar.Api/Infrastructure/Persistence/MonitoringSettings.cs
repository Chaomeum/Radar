using Radar.Api.Domain.Monitoring;

namespace Radar.Api.Infrastructure.Persistence;

/// <summary>How often a client (tenant) wants its active suppliers screened again, and when that happens next. One row per tenant.</summary>
public sealed class MonitoringSettings
{
    /// <summary>The tenant; also the key.</summary>
    public Guid TenantId { get; set; }

    /// <summary>The application that saved the settings: its sources create the screenings and its webhook receives the events.</summary>
    public Guid ApplicationId { get; set; }

    public bool IsEnabled { get; set; }

    public MonitoringFrequency Frequency { get; set; }

    /// <summary><c>HH:mm</c> in <see cref="TimeZone"/>.</summary>
    public required string TimeOfDay { get; set; }

    /// <summary>IANA time zone id (<c>UTC</c>, <c>America/Lima</c>).</summary>
    public required string TimeZone { get; set; }

    /// <summary>Day of the week for the weekly and biweekly frequencies (0 = Sunday).</summary>
    public int DayOfWeek { get; set; }

    /// <summary>Day of the month (1 to 31) for the monthly frequency; shorter months use their last day.</summary>
    public int DayOfMonth { get; set; }

    /// <summary>Notify only when something changed; off, a run without changes also sends its summary.</summary>
    public bool NotifyOnlyOnChanges { get; set; }

    /// <summary>Addresses that receive the run summary by email, separated by <c>;</c>; validated by the API.</summary>
    public string? NotifyEmails { get; set; }

    /// <summary>Also email the active <c>Client</c> users bound to the tenant.</summary>
    public bool NotifyClientUsers { get; set; }

    public DateTimeOffset? NextRunAt { get; set; }

    public DateTimeOffset? LastRunAt { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}
