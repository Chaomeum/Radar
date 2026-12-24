using Radar.Contracts;

namespace Radar.Sources.Classification;

/// <summary>The subject as the classifier sees it.</summary>
/// <param name="Name">Name as written in the request.</param>
/// <param name="Type">Company or Person.</param>
/// <param name="Country">ISO 3166-1 alpha-2 country, if known.</param>
/// <param name="TaxId">Tax or identity document, if known (e.g. the RUC).</param>
public sealed record ClassificationSubject(string Name, SubjectType Type, string? Country, string? TaxId);
