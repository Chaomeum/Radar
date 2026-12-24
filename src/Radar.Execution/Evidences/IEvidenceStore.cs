using Radar.Contracts;
using Radar.Sources;

namespace Radar.Execution.Evidences;

/// <summary>Stores the evidences a source captured and returns how the result refers to them.</summary>
public interface IEvidenceStore
{
    Task<EvidenceMessage> SaveAsync(EvidenceLocation location, CapturedEvidence evidence, CancellationToken cancellationToken);
}
