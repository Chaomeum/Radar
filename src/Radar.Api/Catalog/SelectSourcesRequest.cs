using Radar.Contracts;

namespace Radar.Api.Catalog;

/// <summary>The new selection of sources of the tenant.</summary>
public sealed class SelectSourcesRequest
{
    /// <summary>Codes of the sources that the tenant uses (for example <c>["OFAC","ONU","AM"]</c>). An empty list leaves it without sources.</summary>
    public IReadOnlyList<string>? Sources { get; init; }
}
