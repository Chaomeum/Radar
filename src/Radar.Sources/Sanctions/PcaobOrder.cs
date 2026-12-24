namespace Radar.Sources.Sanctions;

/// <summary>A PCAOB disciplinary order as the public search index describes it.</summary>
/// <param name="Title">Respondents named in the order.</param>
/// <param name="Description">Summary of the sanctions.</param>
/// <param name="EffectiveDate">Effective date of the order.</param>
/// <param name="DocumentUrl">Link to the PDF of the order.</param>
public sealed record PcaobOrder(string Title, string? Description, DateOnly? EffectiveDate, string? DocumentUrl);
