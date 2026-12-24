using System.Globalization;
using System.Xml;
using System.Xml.Linq;

namespace Radar.Sources.Sanctions;

/// <summary>Reads the consolidated financial sanctions list of the European Union (XML of the Financial Sanctions Files).</summary>
public static class EuListParser
{
    private static readonly XNamespace Ns = "http://eu.europa.ec/fpi/fsd/export";

    /// <summary>The parsed entries and the date the file was generated.</summary>
    public sealed record Result(IReadOnlyList<SanctionsEntry> Entries, DateTimeOffset? GeneratedAt);

    /// <summary>Parses the XML text one entry at a time, so the 25 MB file is never loaded as a single tree; DTDs are rejected.</summary>
    public static Result Parse(string xml, string detailsUrl)
    {
        ArgumentNullException.ThrowIfNull(xml);

        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, IgnoreComments = true };
        using var text = new StringReader(xml);
        using var reader = XmlReader.Create(text, settings);

        DateTimeOffset? generatedAt = null;
        var entries = new List<SanctionsEntry>();
        while (!reader.EOF)
        {
            if (reader.NodeType != XmlNodeType.Element)
            {
                reader.Read();
                continue;
            }

            if (reader.LocalName == "export")
            {
                generatedAt = DateTimeOffset.TryParse(reader.GetAttribute("generationDate"), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var date) ? date : null;
                reader.Read();
            }
            else if (reader.LocalName == "sanctionEntity")
            {
                if (ToEntry((XElement)XNode.ReadFrom(reader), detailsUrl) is { } entry)
                {
                    entries.Add(entry);
                }
            }
            else
            {
                reader.Read();
            }
        }

        return new Result(entries, generatedAt);
    }

    private static SanctionsEntry? ToEntry(XElement entity, string detailsUrl)
    {
        var names = entity.Elements(Ns + "nameAlias")
            .Select(alias => (Name: Clean((string?)alias.Attribute("wholeName")), Strong: !string.Equals((string?)alias.Attribute("strong"), "false", StringComparison.OrdinalIgnoreCase)))
            .Where(alias => alias.Name is not null)
            .ToList();
        if (names.Count == 0)
        {
            return null;
        }

        var primary = (names.FirstOrDefault(alias => alias.Strong) is { Name: not null } strong ? strong : names[0]).Name!;
        var code = (string?)entity.Element(Ns + "subjectType")?.Attribute("code");
        var kind = code switch
        {
            "person" => SanctionsEntryKind.Individual,
            "enterprise" => SanctionsEntryKind.Entity,
            _ => SanctionsEntryKind.Vessel,
        };

        var regulations = entity.Elements(Ns + "regulation").ToList();
        var remark = Clean(string.Join(' ', entity.Elements(Ns + "remark").Select(element => element.Value)));
        var numbers = entity.Elements(Ns + "identification").Select(identification => Clean((string?)identification.Attribute("number")));

        return new SanctionsEntry
        {
            ListCode = "UE",
            EntryId = (string?)entity.Attribute("logicalId") ?? primary,
            PrimaryName = primary,
            Kind = kind,
            Aliases = [.. names.Select(alias => alias.Name!).Where(name => !string.Equals(name, primary, StringComparison.OrdinalIgnoreCase)).Distinct(StringComparer.OrdinalIgnoreCase)],
            Programs = [.. regulations.Select(regulation => Clean((string?)regulation.Attribute("programme"))).OfType<string>().Distinct(StringComparer.Ordinal)],
            Remarks = remark,
            Documents = DocumentExtractor.Extract([.. numbers, remark]),
            ListedOn = EarliestEntryIntoForce(regulations),
            ReferenceNumber = Clean((string?)entity.Attribute("euReferenceNumber")),
            Nationalities = [.. entity.Elements(Ns + "citizenship").Select(citizenship => Clean((string?)citizenship.Attribute("countryDescription"))).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase)],
            DetailsUrl = detailsUrl,
        };
    }

    private static DateOnly? EarliestEntryIntoForce(IEnumerable<XElement> regulations)
    {
        DateOnly? earliest = null;
        foreach (var regulation in regulations)
        {
            if (DateOnly.TryParseExact((string?)regulation.Attribute("entryIntoForceDate"), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) && (earliest is null || date < earliest))
            {
                earliest = date;
            }
        }

        return earliest;
    }

    private static string? Clean(string? value)
    {
        var text = value?.Trim();
        return string.IsNullOrEmpty(text) ? null : text;
    }
}
