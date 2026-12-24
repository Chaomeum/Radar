using System.Text.Json.Serialization;

namespace Radar.Sources.Peru;

/// <summary>An economic activity, e.g. <c>Principal - 4100 - CONSTRUCTION OF BUILDINGS</c> (SUNAT writes the description in Spanish).</summary>
/// <param name="Type"><c>Principal</c>, <c>Secundaria 1</c>, <c>Secundaria 2</c>…</param>
/// <param name="IsicCode">CIIU (ISIC) code.</param>
/// <param name="Description">Description as SUNAT writes it.</param>
public sealed record SunatActivity(
    [property: JsonPropertyName("tipo")] string Type,
    [property: JsonPropertyName("ciiu")] string? IsicCode,
    [property: JsonPropertyName("descripcion")] string Description);
