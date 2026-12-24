namespace Radar.Sources.Sanctions;

/// <summary>A party of a record of the Oficina Anticorrupcion registers, as the columns of the CSV give it.</summary>
/// <param name="Role">Role in the record (the official or the giver).</param>
/// <param name="NameColumns">Columns joined to form the name.</param>
/// <param name="TaxIdColumn">Column with the CUIT or CUIL, if the register has one.</param>
public sealed record ArgentinaAnticorruptionParty(string Role, IReadOnlyList<string> NameColumns, string? TaxIdColumn);
