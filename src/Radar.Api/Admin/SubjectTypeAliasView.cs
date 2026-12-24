using Radar.Contracts;

namespace Radar.Api.Admin;

/// <summary>An alias of the subject type, as EY administers it.</summary>
/// <param name="Id">Alias id.</param>
/// <param name="Alias">The alias as typed, trimmed.</param>
/// <param name="NormalizedAlias">The key requests are compared by: no diacritics, lower case, letters and digits only.</param>
/// <param name="Type">The subject type it stands for: <c>Company</c> or <c>Person</c>.</param>
/// <param name="CreatedAt">When it was created.</param>
/// <param name="UpdatedAt">When it last changed.</param>
public sealed record SubjectTypeAliasView(
    Guid Id,
    string Alias,
    string NormalizedAlias,
    SubjectType Type,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);
