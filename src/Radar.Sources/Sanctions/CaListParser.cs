using System.Globalization;
using System.Xml.Linq;

namespace Radar.Sources.Sanctions;

/// <summary>Reads the Consolidated Canadian Autonomous Sanctions List (SEMA, Global Affairs Canada) in XML.</summary>
public static class CaListParser
{
    public static IReadOnlyList<SanctionsEntry> Parse(string xml, string detailsUrl)
    {
        ArgumentNullException.ThrowIfNull(xml);

        var document = XDocument.Parse(xml);
        var entries = new List<SanctionsEntry>();
        foreach (var record in document.Root!.Elements("record"))
        {
            var entity = Text(record, "EntityOrShip-EntiteOuNavire");
            var surname = Text(record, "LastName-NomDeFamille");
            var given = Text(record, "GivenName-Prenom");
            var name = entity ?? string.Join(' ', new[] { given, surname }.Where(part => part is not null));
            if (string.IsNullOrWhiteSpace(name))
            {
                continue;
            }

            var kind = Text(record, "ShipIMONumber-NumeroOMIDuNavire") is not null
                ? SanctionsEntryKind.Vessel
                : entity is not null ? SanctionsEntryKind.Entity : SanctionsEntryKind.Individual;
            var country = Text(record, "Country-Pays")?.Split('/')[0].Trim();
            var item = Text(record, "Item-NumeroDarticle");
            var schedule = Text(record, "Schedule-Annexe");
            var aliases = (Text(record, "Aliases-Alias") ?? string.Empty)
                .Split([';', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            var listed = DateOnly.TryParse(Text(record, "DateOfListing-DateDinscription"), CultureInfo.InvariantCulture, out var date) ? date : (DateOnly?)null;

            entries.Add(new SanctionsEntry
            {
                ListCode = "CA",
                EntryId = $"{schedule}-{item}-{name}",
                PrimaryName = name,
                Kind = kind,
                Aliases = aliases,
                Programs = country is null ? [] : [country],
                ListedOn = listed,
                ReferenceNumber = schedule is null ? null : $"{schedule}, item {item}",
                Nationalities = country is null ? [] : [country],
                DetailsUrl = detailsUrl,
            });
        }

        return entries;
    }

    private static string? Text(XElement record, string name) =>
        record.Element(name)?.Value is { } value && !string.IsNullOrWhiteSpace(value) ? value.Trim() : null;
}
