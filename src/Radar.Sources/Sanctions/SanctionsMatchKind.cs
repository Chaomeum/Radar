using Radar.Contracts;
using Radar.Sources.Matching;

namespace Radar.Sources.Sanctions;

/// <summary>How the subject matched an entry.</summary>
public enum SanctionsMatchKind
{
    Name,
    Document,
    NameAndDocument,
}
