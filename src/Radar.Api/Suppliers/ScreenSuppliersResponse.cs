namespace Radar.Api.Suppliers;

/// <summary>What a bulk screening of suppliers did.</summary>
/// <param name="Created">Screenings created, or recovered by a replayed Idempotency-Key.</param>
/// <param name="Screenings">One entry per supplier screened.</param>
/// <param name="Failed">Suppliers whose screening could not be created, so the rest still went through.</param>
/// <param name="Skipped">Ids of archived suppliers that were left out.</param>
public sealed record ScreenSuppliersResponse(
    int Created,
    IReadOnlyList<SupplierScreeningLink> Screenings,
    IReadOnlyList<SupplierScreeningFailure> Failed,
    IReadOnlyList<Guid> Skipped);
