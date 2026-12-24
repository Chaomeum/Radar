namespace Radar.Sources.Sanctions;

/// <summary>A record of an Oficina Anticorrupcion register that names the subject.</summary>
/// <param name="Role">Role of the subject in the record.</param>
/// <param name="Name">Name as the record writes it.</param>
/// <param name="Score">Match score, 0 to 1 (1 when the tax id matches).</param>
/// <param name="ByTaxId">Whether the tax id matched.</param>
/// <param name="Record">Record number.</param>
/// <param name="Detail">Description of the gift or trip.</param>
public sealed record ArgentinaAnticorruptionMatch(string Role, string Name, decimal Score, bool ByTaxId, string Record, string Detail);
