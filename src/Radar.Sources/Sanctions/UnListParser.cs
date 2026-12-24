using System.Globalization;
using System.Xml;
using System.Xml.Linq;

namespace Radar.Sources.Sanctions;

/// <summary>Reads the consolidated list of the UN Security Council (XML).</summary>
public static class UnListParser
{
    /// <summary>The parsed entries and the date the list was generated.</summary>
    /// <param name="Entries">Individuals and entities.</param>
    /// <param name="GeneratedAt">The <c>dateGenerated</c> attribute.</param>
    public sealed record Result(IReadOnlyList<SanctionsEntry> Entries, DateTimeOffset? GeneratedAt);

    /// <summary>Parses the XML text; DTDs and external entities are rejected.</summary>
    public static Result Parse(string xml, string detailsUrl)
    {
        ArgumentNullException.ThrowIfNull(xml);

        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            IgnoreComments = true,
        };

        using var text = new StringReader(xml);
        using var reader = XmlReader.Create(text, settings);
        return Parse(XDocument.Load(reader, LoadOptions.None), detailsUrl);
    }

    public static Result Parse(XDocument document, string detailsUrl)
    {
        ArgumentNullException.ThrowIfNull(document);
        var root = document.Root ?? throw new FormatException("The UN list is empty.");

        var generatedAt = DateTimeOffset.TryParse((string?)root.Attribute("dateGenerated"), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var date)
            ? date
            : (DateTimeOffset?)null;

        var entries = new List<SanctionsEntry>();
        foreach (var individual in root.Elements("INDIVIDUALS").Elements("INDIVIDUAL"))
        {
            var name = JoinNames(individual, "FIRST_NAME", "SECOND_NAME", "THIRD_NAME", "FOURTH_NAME");
            if (name is null)
            {
                continue;
            }

            var documents = individual.Elements("INDIVIDUAL_DOCUMENT").Select(d => Text(d.Element("NUMBER"))).ToArray();
            entries.Add(Entry(individual, name, SanctionsEntryKind.Individual, Aliases(individual, "INDIVIDUAL_ALIAS"), documents, detailsUrl) with
            {
                Nationalities = [.. individual.Elements("NATIONALITY").Elements("VALUE").Select(Text).OfType<string>()],
            });
        }

        foreach (var entity in root.Elements("ENTITIES").Elements("ENTITY"))
        {
            if (Text(entity.Element("FIRST_NAME")) is not { } name)
            {
                continue;
            }

            entries.Add(Entry(entity, name, SanctionsEntryKind.Entity, Aliases(entity, "ENTITY_ALIAS"), [], detailsUrl));
        }

        return new Result(entries, generatedAt);
    }

    private static SanctionsEntry Entry(XElement element, string name, SanctionsEntryKind kind, IReadOnlyList<string> aliases, string?[] documentNumbers, string detailsUrl)
    {
        var comments = Text(element.Element("COMMENTS1"));
        return new SanctionsEntry
        {
            ListCode = "ONU",
            EntryId = Text(element.Element("DATAID")) ?? Text(element.Element("REFERENCE_NUMBER")) ?? name,
            PrimaryName = name,
            Kind = kind,
            Aliases = aliases,
            Programs = Text(element.Element("UN_LIST_TYPE")) is { } program ? [program] : [],
            Remarks = comments,
            Documents = DocumentExtractor.Extract([.. documentNumbers, comments]),
            ListedOn = DateOnly.TryParseExact(Text(element.Element("LISTED_ON")), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var listedOn) ? listedOn : null,
            ReferenceNumber = Text(element.Element("REFERENCE_NUMBER")),
            DetailsUrl = detailsUrl,
        };
    }

    private static List<string> Aliases(XElement element, string aliasElement) =>
    [
        .. element.Elements(aliasElement)
            .Where(alias => !string.Equals(Text(alias.Element("QUALITY")), "Low", StringComparison.OrdinalIgnoreCase))
            .Select(alias => Text(alias.Element("ALIAS_NAME")))
            .OfType<string>()
            .Distinct(StringComparer.OrdinalIgnoreCase),
    ];

    private static string? JoinNames(XElement element, params string[] names)
    {
        var parts = names.Select(name => Text(element.Element(name))).OfType<string>().ToArray();
        return parts.Length == 0 ? null : string.Join(' ', parts);
    }

    private static string? Text(XElement? element)
    {
        var value = element?.Value.Trim();
        return string.IsNullOrEmpty(value) ? null : value;
    }
}
