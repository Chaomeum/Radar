namespace Radar.Sources.Sanctions;

/// <summary>A dataset of the Oficina Anticorrupcion open data portal and the columns that name the parties of each record.</summary>
/// <param name="Code">Source code.</param>
/// <param name="Title">Name of the register, for the findings.</param>
/// <param name="PackageId">CKAN package of the dataset (its first CSV resource is the latest cut).</param>
/// <param name="Parties">Party columns: the role, the columns that make up the name and the column with the tax id (CUIT/CUIL).</param>
/// <param name="DetailPrefixes">Column prefixes whose values describe the record (the gift, the trip).</param>
public sealed record ArgentinaAnticorruptionDataset(
    string Code,
    string Title,
    string PackageId,
    IReadOnlyList<ArgentinaAnticorruptionParty> Parties,
    IReadOnlyList<string> DetailPrefixes);
