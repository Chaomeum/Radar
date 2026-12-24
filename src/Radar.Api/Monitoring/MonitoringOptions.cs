namespace Radar.Api.Monitoring;

/// <summary>Settings of the periodic monitoring of the suppliers (<c>Radar:Monitoring</c>).</summary>
public sealed class MonitoringOptions
{
    /// <summary>The configuration section.</summary>
    public const string SectionName = "Radar:Monitoring";

    /// <summary>Whether this instance runs the scheduler. Tenants are opt-in, so it is on by default; turn it off in instances that only serve the API.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Pause between rounds of the scheduler.</summary>
    public int IntervalSeconds { get; set; } = 60;

    /// <summary>
    /// Minutes after which a run whose screenings did not end is closed, and its pending suppliers reported as failed. With
    /// <see cref="PacedRelease"/> they count from the last screening the run released or saw end, not from its start.
    /// </summary>
    public int RunTimeoutMinutes { get; set; } = 120;

    /// <summary>Minutes a run stays in Starting before another round resumes its launch (the instance that began it probably died).</summary>
    public int StartingStaleMinutes { get; set; } = 5;

    /// <summary>
    /// Whether a run started by hand is only claimed in the request, which answers with the run in Starting, and the scheduler launches it
    /// in the background (ADR 0011, Busy Front End). Off by default: the request then creates the screenings itself.
    /// </summary>
    public bool LaunchInBackground { get; set; }

    /// <summary>
    /// Whether a run registers all its suppliers but screens them in blocks at the pace of the client (ADR 0011, step 4, Process Manager):
    /// each round of the scheduler releases the next block only while the client has fewer than <see cref="MaxOpenScreeningsPerTenant"/>
    /// monitoring screenings open, and <see cref="RunTimeoutMinutes"/> counts from the last progress of the run instead of its start.
    /// Off by default: the launch then creates every screening at once.
    /// </summary>
    public bool PacedRelease { get; set; }

    /// <summary>With <see cref="PacedRelease"/>, most monitoring screenings (pending or running) a client has open at a time.</summary>
    public int MaxOpenScreeningsPerTenant { get; set; } = 10;

    /// <summary>Minutes that must pass between two runs started by hand.</summary>
    public int ManualRunCooldownMinutes { get; set; } = 15;

    /// <summary>Most monitoring schedules a client can have.</summary>
    public int MaxSchedulesPerTenant { get; set; } = 20;

    /// <summary>A supplier that another run of the client already screened in the last minutes is left out of a scheduled run, so overlapping schedules do not screen it twice.</summary>
    public int DedupeWindowMinutes { get; set; } = 60;

    /// <summary>Most suppliers a run screens; the rest wait for the next run (by name).</summary>
    public int MaxSuppliersPerRun { get; set; } = 1000;

    /// <summary>Most <c>supplier.findings.changed</c> webhook events a run sends.</summary>
    public int MaxSupplierEventsPerRun { get; set; } = 50;

    /// <summary>Most suppliers listed in the summary notification of a run.</summary>
    public int MaxSuppliersInSummary { get; set; } = 10;
}
