namespace Radar.Sources.Sanctions;

/// <summary>Reads the OFAC SDN list in its legacy CSV format (<c>SDN.CSV</c> plus the aliases of <c>ALT.CSV</c>).</summary>
public static class OfacSdnParser
{
    public const string DefaultDetailsUrlTemplate = "https://sanctionssearch.ofac.treas.gov/Details.aspx?id={id}";

    private const string Null = "-0-";

    /// <param name="sdnCsv">Columns: ent_num, SDN_Name, SDN_Type, Program, Title, Call_Sign, Vess_type, Tonnage, GRT, Vess_flag, Vess_owner, Remarks.</param>
    /// <param name="altCsv">Columns: ent_num, alt_num, alt_type, alt_name, alt_remarks.</param>
    /// <param name="detailsUrlTemplate">URL of an entry, with <c>{id}</c> as the placeholder of the entry number.</param>
    public static IReadOnlyList<SanctionsEntry> Parse(string sdnCsv, string? altCsv, string detailsUrlTemplate = DefaultDetailsUrlTemplate)
    {
        ArgumentNullException.ThrowIfNull(sdnCsv);

        var aliases = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        if (altCsv is not null)
        {
            foreach (var row in CsvParser.Parse(altCsv))
            {
                if (row.Length < 4 || Value(row[0]) is not { } entryId || Value(row[3]) is not { } alias)
                {
                    continue;
                }

                if (!aliases.TryGetValue(entryId, out var list))
                {
                    aliases[entryId] = list = [];
                }

                list.Add(alias);
            }
        }

        var entries = new List<SanctionsEntry>();
        foreach (var row in CsvParser.Parse(sdnCsv))
        {
            if (row.Length < 3 || Value(row[0]) is not { } entryId || Value(row[1]) is not { } name)
            {
                continue;
            }

            var remarks = row.Length > 11 ? Value(row[11]) : null;
            var entryAliases = aliases.GetValueOrDefault(entryId) ?? [];
            entries.Add(new SanctionsEntry
            {
                ListCode = "OFAC",
                EntryId = entryId,
                PrimaryName = name,
                Kind = KindOf(Value(row[2])),
                Aliases = entryAliases,
                Programs = row.Length > 3 ? Programs(Value(row[3])) : [],
                Remarks = remarks,
                Documents = DocumentExtractor.Extract(remarks),
                DetailsUrl = detailsUrlTemplate.Replace("{id}", Uri.EscapeDataString(entryId), StringComparison.Ordinal),
            });
        }

        return entries;
    }

    private static string? Value(string field)
    {
        var trimmed = field.Trim();
        return trimmed.Length == 0 || trimmed == Null ? null : trimmed;
    }

    private static SanctionsEntryKind KindOf(string? sdnType) => sdnType?.ToUpperInvariant() switch
    {
        "INDIVIDUAL" => SanctionsEntryKind.Individual,
        "VESSEL" => SanctionsEntryKind.Vessel,
        "AIRCRAFT" => SanctionsEntryKind.Aircraft,
        _ => SanctionsEntryKind.Entity,
    };

    private static string[] Programs(string? programs) =>
        programs is null ? [] : programs.Split(['[', ']'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}
