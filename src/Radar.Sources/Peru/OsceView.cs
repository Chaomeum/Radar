namespace Radar.Sources.Peru;

/// <summary>What an <see cref="OsceScraper"/> reads from the OSCE (Peru's public procurement oversight) provider API.</summary>
public enum OsceView
{
    /// <summary>Provider profile: registration status, fitness to contract, sanctions and penalties.</summary>
    Profile,

    /// <summary>Contracts the provider has signed with the State.</summary>
    Contracts,
}
