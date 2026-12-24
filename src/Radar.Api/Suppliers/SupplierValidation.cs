namespace Radar.Api.Suppliers;

/// <summary>The outcome of validating a supplier: the normalized supplier, or every issue found.</summary>
/// <param name="Input">The supplier; null when there are issues.</param>
/// <param name="Issues">The issues; empty when the supplier is valid.</param>
public sealed record SupplierValidation(SupplierInput? Input, IReadOnlyList<SupplierIssue> Issues);
