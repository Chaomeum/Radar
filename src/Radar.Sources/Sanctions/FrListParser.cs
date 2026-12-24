using System.Globalization;
using System.Text.Json;

namespace Radar.Sources.Sanctions;

/// <summary>Reads the Liste Unique (national asset freeze register) of the French Treasury (JSON).</summary>
public static class FrListParser
{
    /// <summary>The parsed entries and the publication date.</summary>
    public sealed record Result(IReadOnlyList<SanctionsEntry> Entries, DateTimeOffset? PublishedAt);

    public static Result Parse(string json, string detailsUrl)
    {
        ArgumentNullException.ThrowIfNull(json);

        using var document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 32 });
        var publications = document.RootElement.GetProperty("Publications");
        var publishedAt = publications.TryGetProperty("DatePublication", out var published) && published.TryGetDateTimeOffset(out var date) ? date : (DateTimeOffset?)null;

        var entries = new List<SanctionsEntry>();
        foreach (var record in publications.GetProperty("PublicationDetail").EnumerateArray())
        {
            if (record.TextOrNull("Nom") is not { } surname)
            {
                continue;
            }

            var fields = record.TryGetProperty("RegistreDetail", out var details) ? details.EnumerateArray().ToList() : [];
            var given = Values(fields, "PRENOM", "Prenom").FirstOrDefault();
            var kind = record.TextOrNull("Nature") switch
            {
                "Personne physique" => SanctionsEntryKind.Individual,
                "Personne morale" => SanctionsEntryKind.Entity,
                _ => SanctionsEntryKind.Vessel,
            };

            var reasons = string.Join(' ', Values(fields, "MOTIFS", "Motifs"));
            var numbers = Values(fields, "PASSEPORT", "NumeroPasseport").Concat(Values(fields, "AUTRE_IDENTITE", "NumeroCarte")).Concat(Values(fields, "IDENTIFICATION", "Identification"));
            var id = record.TryGetProperty("IdRegistre", out var idProperty) ? idProperty.ToString() : surname;

            entries.Add(new SanctionsEntry
            {
                ListCode = "FR",
                EntryId = id,
                PrimaryName = given is null ? surname : $"{given} {surname}",
                Kind = kind,
                Aliases = [.. Values(fields, "ALIAS", "Alias").Distinct(StringComparer.OrdinalIgnoreCase)],
                Programs = [.. Values(fields, "FONDEMENT_JURIDIQUE", "FondementJuridiqueLabel").Distinct(StringComparer.Ordinal)],
                Remarks = reasons.Length == 0 ? null : reasons,
                Documents = DocumentExtractor.Extract([.. numbers, reasons]),
                ReferenceNumber = Values(fields, "REFERENCE_UE", "ReferenceUe").FirstOrDefault() ?? Values(fields, "REFERENCE_ONU", "ReferenceOnu").FirstOrDefault(),
                Nationalities = [.. Values(fields, "NATIONALITE", "Pays").Distinct(StringComparer.OrdinalIgnoreCase)],
                DetailsUrl = detailsUrl,
            });
        }

        return new Result(entries, publishedAt);
    }
    // The values of one kind of field ("ALIAS", "PRENOM"...) of a record.
    private static IEnumerable<string> Values(List<JsonElement> fields, string type, string property)
    {
        foreach (var field in fields)
        {
            if (field.TextOrNull("TypeChamp") != type || !field.TryGetProperty("Valeur", out var values) || values.ValueKind != JsonValueKind.Array)
            {
                continue;
            }

            foreach (var value in values.EnumerateArray())
            {
                if (value.TextOrNull(property) is { } text)
                {
                    yield return text;
                }
            }
        }
    }
}
