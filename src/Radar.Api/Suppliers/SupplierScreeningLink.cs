namespace Radar.Api.Suppliers;

/// <summary>The screening created for a supplier.</summary>
/// <param name="SupplierId">Id of the supplier.</param>
/// <param name="ScreeningId">Id of the screening.</param>
/// <param name="Replayed">True if the Idempotency-Key had already created it.</param>
public sealed record SupplierScreeningLink(Guid SupplierId, Guid ScreeningId, bool Replayed);
