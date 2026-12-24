namespace Radar.Api.Suppliers;

/// <summary>A problem found in one field of a supplier.</summary>
/// <param name="Field">The field: name, type, country or taxId.</param>
/// <param name="Code">One of <see cref="SupplierRowCodes"/>.</param>
/// <param name="Message">What is wrong, in English.</param>
public sealed record SupplierIssue(string Field, string Code, string Message);
