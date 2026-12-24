using System.Text.Json;
using Radar.Api.Domain.Screening;
using Radar.Contracts;

namespace Radar.Api.Screening;

/// <summary>The minimal data of the subject: no alias, birth date or nationality.</summary>
public sealed record ScreeningSubjectInput
{
    /// <summary>Full name of the person, or business name of the company.</summary>
    public string? Name { get; init; }

    /// <summary><c>Company</c> or <c>Person</c>.</summary>
    public SubjectType? Type { get; init; }

    /// <summary>Country: ISO code (<c>PE</c>, <c>PER</c>) or name (<c>Peru</c>, <c>Spain</c>, or the name in Spanish); it is stored as ISO alpha-2. Without it, the sources of a country are skipped.</summary>
    public string? Country { get; init; }

    /// <summary>Tax id (for example, the RUC in Peru). Without it, the sources that search by document are skipped.</summary>
    public string? TaxId { get; init; }

    /// <summary>
    /// Kind of document that <c>taxId</c> holds, as a short code (for example <c>RUC</c>, <c>DNI</c>, <c>NIT</c>, <c>CE</c>, <c>PASSPORT</c>).
    /// Optional and informative: it is stored and returned, but the sources keep searching by <c>taxId</c> alone.
    /// </summary>
    public string? DocumentType { get; init; }
}
