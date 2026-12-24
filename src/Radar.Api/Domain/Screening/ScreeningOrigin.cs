namespace Radar.Api.Domain.Screening;

/// <summary>What started a screening.</summary>
public enum ScreeningOrigin
{
    /// <summary>A person or an application asked for it.</summary>
    Manual,

    /// <summary>Radar started it by itself (scheduled monitoring).</summary>
    Automatic,
}
