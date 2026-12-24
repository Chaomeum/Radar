using Radar.Contracts;
using Radar.Sources.Matching;

namespace Radar.Sources.Sanctions;

/// <summary>An entry with its names already normalized.</summary>
public sealed class IndexedSanctionsEntry
{
    private IndexedSanctionsEntry(SanctionsEntry entry, IReadOnlyList<IndexedName> names, IReadOnlySet<string> documents)
    {
        Entry = entry;
        Names = names;
        Documents = documents;
    }

    public SanctionsEntry Entry { get; }
    public IReadOnlyList<IndexedName> Names { get; }
    public IReadOnlySet<string> Documents { get; }

    internal static IndexedSanctionsEntry Create(SanctionsEntry entry)
    {
        var type = entry.Kind == SanctionsEntryKind.Individual ? SubjectType.Person : SubjectType.Company;
        var names = new List<IndexedName>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        void Add(string name, bool isAlias)
        {
            var normalized = NormalizedName.For(name, type);
            if (normalized.Value.Length > 0 && seen.Add(normalized.Value))
            {
                names.Add(new IndexedName(name, normalized, isAlias));
            }
        }

        Add(entry.PrimaryName, isAlias: false);
        foreach (var alias in entry.Aliases)
        {
            Add(alias, isAlias: true);
        }

        return new IndexedSanctionsEntry(entry, names, new HashSet<string>(entry.Documents, StringComparer.Ordinal));
    }
}
