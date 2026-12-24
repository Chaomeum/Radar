namespace Radar.Execution.Evidences;

/// <summary>
/// The <c>Radar:Evidences</c> section. Locally the evidences go to Azurite (<c>UseDevelopmentStorage=true</c>);
/// in Azure, set <see cref="ServiceUri"/> and the managed identity signs in.
/// </summary>
public sealed class EvidenceStorageOptions
{
    public const string SectionName = "Radar:Evidences";
    public const string DefaultContainerName = "radar-evidences";
    public const string DevelopmentConnectionString = "UseDevelopmentStorage=true";

    /// <summary>Storage connection string; ignored when <see cref="ServiceUri"/> is set.</summary>
    public string? ConnectionString { get; set; }

    /// <summary>Blob endpoint (<c>https://&lt;account&gt;.blob.core.windows.net</c>), used with <c>DefaultAzureCredential</c>.</summary>
    public string? ServiceUri { get; set; }

    public string ContainerName { get; set; } = DefaultContainerName;
}
