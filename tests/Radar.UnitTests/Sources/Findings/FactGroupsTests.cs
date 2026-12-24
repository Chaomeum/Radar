using Radar.Sources.Findings;

namespace Radar.UnitTests.Sources.Findings;

public sealed class FactGroupsTests
{
    private static readonly DateOnly Day = new(2026, 8, 7);

    [Fact]
    public void publications_with_the_same_title_and_date_are_one_fact_ignoring_case_accents_and_punctuation()
    {
        var groups = FactGroups.ByTitleAndDate(
            new (string Title, DateOnly? Date)[] { ("Fiscalía acusa a Cosapi", Day), ("FISCALIA ACUSA A  COSAPI.", Day), ("Fiscalía acusa a Cosapi", Day.AddDays(1)), ("Otra", Day) },
            item => item.Title,
            item => item.Date);

        Assert.Equal([2, 1, 1], groups.Select(group => group.Count));
    }

    [Fact]
    public void articles_are_one_fact_when_the_canonical_url_matches_or_the_title_matches_within_two_days()
    {
        var start = new DateTimeOffset(2026, 11, 30, 0, 0, 0, TimeSpan.Zero);
        var items = new (string Url, string Title, DateTimeOffset? Date)[]
        {
            ("https://www.a.pe/nota?utm_source=x", "Uno", start),
            ("https://a.pe/nota/", "Distinto", start.AddDays(40)),
            ("https://b.pe/copia", "Cosapi acusada", start),
            ("https://c.pe/copia", "COSAPI ACUSADA!", start.AddDays(2)),
            ("https://d.pe/copia", "Cosapi acusada", start.AddDays(5)),
            ("https://e.pe/sin-fecha", "Cosapi acusada", null),
        };

        var groups = FactGroups.ByUrlOrTitleNearDate(items, item => item.Url, item => item.Title, item => item.Date);

        Assert.Equal([["Uno", "Distinto"], ["Cosapi acusada", "COSAPI ACUSADA!"], ["Cosapi acusada"], ["Cosapi acusada"]], groups.Select(group => group.Select(item => item.Title).ToArray()));
        Assert.Equal(groups.Select(group => group.Count), FactGroups.ByUrlOrTitleNearDate(items, item => item.Url, item => item.Title, item => item.Date).Select(group => group.Count));
    }
}
