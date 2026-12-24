using System.Globalization;
using System.Xml;
using System.Xml.Linq;

namespace Radar.Sources.Sanctions;

/// <summary>Reads the UK Sanctions List (XML), the consolidated list that replaced the OFSI one.</summary>
public static class UkListParser
{
    /// <summary>The parsed entries and the date the list was generated.</summary>
    public sealed record Result(IReadOnlyList<SanctionsEntry> Entries, DateTimeOffset? GeneratedAt);

    private static readonly string[] NameParts = ["Name1", "Name2", "Name3", "Name4", "Name5", "Name6"];
    private static readonly string[] DocumentFields = ["PassportNumber", "NationalIdNumber", "BusinessRegNumber"];

    /// <summary>Parses the XML text one designation at a time; DTDs are rejected.</summary>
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

            switch (reader.LocalName)
            {
                case "DateGenerated":
                    generatedAt = ParseDate(reader.ReadElementContentAsString()) is { } date ? new DateTimeOffset(date.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero) : null;
                    break;
                case "Designation":
                    if (ToEntry((XElement)XNode.ReadFrom(reader), detailsUrl) is { } entry)
                    {
                        entries.Add(entry);
                    }

                    break;
                default:
                    reader.Read();
                    break;
            }
        }

        return new Result(entries, generatedAt);
    }

    private static SanctionsEntry? ToEntry(XElement designation, string detailsUrl)
    {
        var names = designation.Element("Names")?.Elements("Name")
            .Select(name => (
                Text: Clean(string.Join(' ', NameParts.Select(part => Clean((string?)name.Element(part))).OfType<string>())),
                Primary: string.Equals((string?)name.Element("NameType"), "Primary Name", StringComparison.OrdinalIgnoreCase)))
            .Where(name => name.Text is not null)
            .ToList() ?? [];
        if (names.Count == 0)
        {
            return null;
        }

        var primary = (names.FirstOrDefault(name => name.Primary) is { Text: not null } main ? main : names[0]).Text!;
        var kind = (string?)designation.Element("IndividualEntityShip") switch
        {
            "Individual" => SanctionsEntryKind.Individual,
            "Entity" => SanctionsEntryKind.Entity,
            _ => SanctionsEntryKind.Vessel,
        };

        var other = Clean((string?)designation.Element("OtherInformation"));
        var numbers = designation.Descendants().Where(element => DocumentFields.Contains(element.Name.LocalName, StringComparer.Ordinal)).Select(element => Clean(element.Value));
        var id = (string?)designation.Element("UniqueID");

        return new SanctionsEntry
        {
            ListCode = "UK",
            EntryId = id ?? primary,
            PrimaryName = primary,
            Kind = kind,
            Aliases = [.. names.Where(name => !name.Primary).Select(name => name.Text!).Where(name => !string.Equals(name, primary, StringComparison.OrdinalIgnoreCase)).Distinct(StringComparer.OrdinalIgnoreCase)],
            Programs = Clean((string?)designation.Element("RegimeName")) is { } regime ? [regime] : [],
            Remarks = other,
            Documents = DocumentExtractor.Extract([.. numbers, other]),
            ListedOn = ParseDate((string?)designation.Element("DateDesignated")),
            ReferenceNumber = Clean((string?)designation.Element("UNReferenceNumber")) ?? id,
            Nationalities = [.. designation.Descendants("Nationality").Select(nationality => Clean(nationality.Value)).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase)],
            DetailsUrl = detailsUrl,
        };
    }

    private static DateOnly? ParseDate(string? value) =>
        DateOnly.TryParseExact(value?.Trim(), "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;

    private static string? Clean(string? value)
    {
        var text = value?.Trim();
        return string.IsNullOrEmpty(text) ? null : text;
    }
}
