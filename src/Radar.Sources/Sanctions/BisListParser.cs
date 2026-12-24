using System.Globalization;
using System.Text.RegularExpressions;

namespace Radar.Sources.Sanctions;

/// <summary>Reads the Denied Persons List (DPL) of the US Bureau of Industry and Security (CSV).</summary>
public static partial class BisListParser
{
    /// <summary>Parses the CSV; the first row is the header.</summary>
    public static IReadOnlyList<SanctionsEntry> Parse(string csv, string detailsUrl)
    {
        ArgumentNullException.ThrowIfNull(csv);

        var entries = new List<SanctionsEntry>();
        var header = true;
        foreach (var row in CsvParser.Parse(csv.TrimStart('\uFEFF')))
        {
            if (header)
            {
                header = false;
                continue;
            }

            if (row.Length < 5 || Name(row[0]) is not { } name)
            {
                continue;
            }

            entries.Add(new SanctionsEntry
            {
                ListCode = "BIS",
                EntryId = $"{entries.Count + 1}",
                PrimaryName = name,
                Kind = LooksLikeCompany(name) ? SanctionsEntryKind.Entity : SanctionsEntryKind.Individual,
                Programs = [row[4].Trim() is { Length: > 0 } type ? $"DPL {type}" : "DPL"],
                Remarks = $"{row[0].Trim()}. {row[3].Trim()}".Trim(),
                ListedOn = DateOnly.TryParseExact(row[1].Trim(), "M/d/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var effective) ? effective : null,
                ReferenceNumber = row[3].Trim() is { Length: > 0 } citation ? citation : null,
                DetailsUrl = detailsUrl,
            });
        }

        return entries;
    }

    /// <summary>The list has no type column: a name with a corporate word is a company and any other is a person.</summary>
    public static bool LooksLikeCompany(string name) => CompanyWord().IsMatch(name);

    // The first segment of "NAME, STREET, CITY, , COUNTRY, " is the name.
    private static string? Name(string value)
    {
        var name = value.Split(',')[0].Trim();
        return name.Length == 0 ? null : name;
    }

    [GeneratedRegex(@"\b(LTD|LIMITED|LLC|L\.L\.C|INC|INCORPORATED|CORP|CORPORATION|CO|COMPANY|GMBH|S\.?A|SRL|S\.?R\.?L|LLP|PTE|BV|AG|OOO|JSC|FZE|FZC|FZCO|PLC|TRADING|ELECTRONICS|INTERNATIONAL|GROUP|ENTERPRISES?|INDUSTRIES|INDUSTRIAL|AIRLINES?|AVIATION|AIR|CARGO|LOGISTICS|SERVICES|TECHNOLOGY|TECHNOLOGIES|SYSTEMS|IMPORT|EXPORT|TRADERS|SUPPLY|MARINE|SHIPPING|ENGINEERING|COMMERCIAL|FOUNDATION|ASSOCIATES|PARTNERS|HOLDINGS|MACHINERY|AUTO|MOTORS|AVIATIONS)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CompanyWord();
}
