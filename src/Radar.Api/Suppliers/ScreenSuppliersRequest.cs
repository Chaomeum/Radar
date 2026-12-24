namespace Radar.Api.Suppliers;

/// <summary>Body of <c>POST /api/v1/suppliers/screenings</c>.</summary>
public sealed record ScreenSuppliersRequest
{
    /// <summary>The suppliers to screen. Send this or <c>all</c>, not both.</summary>
    public IReadOnlyList<Guid>? SupplierIds { get; init; }

    /// <summary><c>true</c> to screen every active supplier of the client.</summary>
    public bool All { get; init; }

    /// <summary>Codes of the sources to query, among those chosen by the client. Empty or absent: all of them.</summary>
    public IReadOnlyList<string>? Sources { get; init; }

    /// <summary><c>true</c> to ignore the cached results and query every source again.</summary>
    public bool Refresh { get; init; }
}
