namespace Radar.Api.Monitoring;

/// <summary>A finding reduced to what identifies it across screenings.</summary>
/// <param name="Source">Code of the source that reported it.</param>
/// <param name="Fingerprint">Hash of what identifies the finding (see <see cref="FindingFingerprint"/>); the severity is not part of it.</param>
/// <param name="Type">Type of the finding.</param>
/// <param name="Name">Name the source matched, if any.</param>
/// <param name="Severity">Severity: High, Medium, Low or none.</param>
public sealed record FindingFact(string Source, string Fingerprint, string Type, string? Name, string? Severity)
{
    internal bool IdentityPending { get; init; }
}
