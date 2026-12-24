namespace Radar.Api.Infrastructure.Evidences;

/// <summary>Where the evidences of the workers are stored (<c>Radar:Evidences</c>); the API only reads them.</summary>
public sealed class EvidenceStorageOptions
{
    public const string SectionName = "Radar:Evidences";
    public const string DefaultContainerName = "radar-evidences";

    /// <summary>Blob service URI; when set, the API signs in with <c>DefaultAzureCredential</c> (no keys).</summary>
    public Uri? ServiceUri { get; set; }

    /// <summary>Connection string, only for Azurite in local development.</summary>
    public string? ConnectionString { get; set; }

    public string ContainerName { get; set; } = DefaultContainerName;
}
