namespace Radar.Api.Domain.Monitoring;

/// <summary>How often the suppliers of a client are screened again.</summary>
public enum MonitoringFrequency
{
    /// <summary>Every day at the configured time.</summary>
    Daily,

    /// <summary>Every week, on the configured day of the week.</summary>
    Weekly,

    /// <summary>Every two weeks, on the configured day of the week.</summary>
    Biweekly,

    /// <summary>Every month, on the configured day of the month (clamped to the last day of shorter months).</summary>
    Monthly,
}
