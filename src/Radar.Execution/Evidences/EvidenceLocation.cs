using Radar.Contracts;
using Radar.Sources;

namespace Radar.Execution.Evidences;

/// <summary>Where an evidence of a result goes: one per capture, numbered from 1.</summary>
public readonly record struct EvidenceLocation(string TenantCode, Guid ResultId, int Index, DateTimeOffset CapturedAt);
