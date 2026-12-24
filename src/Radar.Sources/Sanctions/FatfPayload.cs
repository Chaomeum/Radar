namespace Radar.Sources.Sanctions;

/// <summary>Stored record of a FATF jurisdiction screening.</summary>
/// <param name="Country">Country code of the subject.</param>
/// <param name="ListName">The FATF list the country is on, if any.</param>
/// <param name="ListVersion">Plenary date of the lists the service holds.</param>
public sealed record FatfPayload(string? Country, string? ListName, string ListVersion);
