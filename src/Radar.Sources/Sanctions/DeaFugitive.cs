namespace Radar.Sources.Sanctions;

/// <summary>A fugitive card of the DEA website.</summary>
/// <param name="Name">Name of the fugitive.</param>
/// <param name="Charges">Alleged federal crimes, as the card states them.</param>
/// <param name="Url">Link to the fugitive page.</param>
public sealed record DeaFugitive(string Name, string Charges, string Url);
