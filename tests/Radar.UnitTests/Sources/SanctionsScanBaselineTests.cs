using System.Diagnostics;
using Radar.Contracts;
using Radar.Sources.Sanctions;
using Xunit.Abstractions;

namespace Radar.UnitTests.Sources;

/// <summary>
/// Local, repeatable baseline of the in-memory sanctions scan (PERF-004, PERF-005): scan time per list and resident size of a
/// list, on a synthetic list of the size of the largest official ones. It prints the numbers and only fails on a regression
/// large enough to matter, so it is safe to run on any runner. The real figures of a deployment come from the plan in
/// <c>docs/performance.md</c>.
/// </summary>
public sealed class SanctionsScanBaselineTests(ITestOutputHelper output)
{
    private const int Entries = 100_000;
    private static readonly string[] Syllables = ["KA", "RI", "MO", "HA", "ME", "ALE", "SAN", "DRO", "VIK", "TOR", "LUI", "SA", "BEL", "NI", "KO", "FA", "TI", "MA", "DEL", "GAR", "ZU", "PE", "LO", "YAN", "RAS", "ABU", "NOR", "IBR", "QUI", "HER"];

    [Fact]
    public void the_scan_of_a_list_of_the_size_of_the_largest_ones_stays_within_the_regression_bound()
    {
        var before = GC.GetTotalMemory(forceFullCollection: true);
        var list = Build(Entries);
        var after = GC.GetTotalMemory(forceFullCollection: true);

        var subjects = Enumerable.Range(0, 40)
            .Select(i => new SubjectDescriptor { Id = Guid.NewGuid(), Type = SubjectType.Person, Name = Name(i * 997 % Entries, typo: i % 2 == 0), Country = "PE" })
            .ToList();
        Screen(list, subjects[0]);

        var timings = new List<double>();
        var matches = 0;
        foreach (var subject in subjects)
        {
            var clock = Stopwatch.StartNew();
            matches += Screen(list, subject).Count;
            timings.Add(clock.Elapsed.TotalMilliseconds);
        }

        timings.Sort();
        var p50 = timings[timings.Count / 2];
        var p95 = timings[(int)Math.Ceiling(timings.Count * 0.95) - 1];
        output.WriteLine($"entries={Entries} list_memory_mb={(after - before) / 1024.0 / 1024.0:F1} scan_p50_ms={p50:F1} scan_p95_ms={p95:F1} matches={matches}");

        Assert.True(matches >= subjects.Count / 2, "The scan lost matches it used to find.");
        Assert.True(p95 < 5000, $"The scan p95 was {p95:F0} ms for {Entries} entries.");
        GC.KeepAlive(list);
    }

    private static IReadOnlyList<SanctionsMatch> Screen(SanctionsList list, SubjectDescriptor subject) =>
        SanctionsScreener.Screen(list, subject, minScore: 85, maxMatches: 20);

    private static SanctionsList Build(int count) => SanctionsList.Build(
        "SYNTH",
        "Synthetic list",
        "https://example.test/list",
        publishedAt: null,
        retrievedAt: DateTimeOffset.UnixEpoch,
        Enumerable.Range(0, count).Select(i => new SanctionsEntry
        {
            ListCode = "SYNTH",
            EntryId = i.ToString(System.Globalization.CultureInfo.InvariantCulture),
            PrimaryName = Name(i, typo: false),
            Kind = SanctionsEntryKind.Individual,
            Aliases = [Name(i + 1, typo: false)],
        }));

    // Deterministic names: the same index always gives the same name; a typo drops one letter of the family name. The words
    // are built from syllables so that the first letters are spread as in a real list, not repeated by a short word pool.
    private static string Name(int index, bool typo)
    {
        var family = Word(index, salt: 1);
        if (typo && family.Length > 4)
        {
            family = family.Remove(2, 1);
        }

        return $"{Word(index, salt: 2)} {Word(index, salt: 3)} {family}";
    }

    private static string Word(int index, uint salt)
    {
        var hash = unchecked(((uint)index * 2654435761u) + (salt * 40503u));
        hash ^= hash >> 15;
        var word = string.Concat(Syllables[(int)(hash % (uint)Syllables.Length)], Syllables[(int)(hash / 31 % (uint)Syllables.Length)], Syllables[(int)(hash / 977 % (uint)Syllables.Length)]);
        return index % 5 == 0 ? word + Syllables[(int)(hash / 7919 % (uint)Syllables.Length)] : word;
    }
}
