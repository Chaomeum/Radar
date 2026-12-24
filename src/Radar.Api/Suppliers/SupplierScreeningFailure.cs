namespace Radar.Api.Suppliers;

/// <summary>A supplier whose screening could not be created.</summary>
/// <param name="SupplierId">Id of the supplier.</param>
/// <param name="Code">The error code, as in the problem details.</param>
/// <param name="Message">What happened, in English.</param>
public sealed record SupplierScreeningFailure(Guid SupplierId, string Code, string Message);
