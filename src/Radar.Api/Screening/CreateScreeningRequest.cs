using System.Text.Json;
using Radar.Api.Domain.Screening;
using Radar.Contracts;

namespace Radar.Api.Screening;

/// <summary>Body of <c>POST /api/v1/screenings</c>.</summary>
public sealed record CreateScreeningRequest
{
    /// <summary>Reference of the calling application (for example, its case id). Radar returns it as is and never interprets it.</summary>
    public string? ExternalReference { get; init; }

    /// <summary>Recommended (default), Exhaustive (all enabled sources) or Custom (explicit sources).</summary>
    public string? Scope { get; init; }

    /// <summary>Codes of the sources to query, among those chosen by the client. Empty or absent: all of them.</summary>
    public IReadOnlyList<string>? Sources { get; init; }

    /// <summary>
    /// <c>true</c> to ignore the cached results and query every source again. By default Radar reuses a recent result of
    /// the same subject, as long as it has not expired (each source defines how long it lasts).
    /// </summary>
    public bool Refresh { get; init; }

    /// <summary>The person or company to search.</summary>
    public ScreeningSubjectInput? Subject { get; init; }
}
