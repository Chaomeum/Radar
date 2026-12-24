using Radar.Api.Domain.Monitoring;

namespace Radar.Api.Monitoring;

/// <summary>One finding that appeared, disappeared or became more severe.</summary>
/// <param name="Change">What happened to it.</param>
/// <param name="Source">Code of the source.</param>
/// <param name="Type">Type of the finding.</param>
/// <param name="Name">Name the source matched, if any.</param>
/// <param name="Severity">Severity now (the previous one for a resolved finding).</param>
/// <param name="PreviousSeverity">Severity before, for a finding whose severity went up.</param>
public sealed record FindingChange(FindingChangeKind Change, string Source, string Type, string? Name, string? Severity, string? PreviousSeverity);
