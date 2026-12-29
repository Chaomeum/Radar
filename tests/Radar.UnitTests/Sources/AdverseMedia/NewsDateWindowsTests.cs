using Radar.Sources.AdverseMedia;

namespace Radar.UnitTests.Sources.AdverseMedia;

public sealed class NewsDateWindowsTests
{
    private static readonly DateOnly Today = new(2027, 1, 2);

    [Fact]
    public void one_year_is_split_into_four_contiguous_windows_the_most_recent_first()
    {
        var windows = NewsDateWindows.Split(Today, lookbackDays: 365, windowDays: 92);

        Assert.Equal(4, windows.Count);
        Assert.Equal((new DateOnly(2026, 10, 3), Today), windows[0]);
        Assert.Equal(new DateOnly(2026, 1, 2), windows[^1].From);
        Assert.All(windows.Zip(windows.Skip(1)), pair => Assert.Equal(pair.First.From.AddDays(-1), pair.Second.To));
    }

    [Fact]
    public void no_window_size_keeps_the_query_without_dates_and_a_long_lookback_is_capped_at_twelve_windows()
    {
        Assert.Empty(NewsDateWindows.Split(Today, lookbackDays: 365, windowDays: 0));

        var windows = NewsDateWindows.Split(Today, lookbackDays: 3650, windowDays: 92);

        Assert.Equal(NewsDateWindows.MaxWindows, windows.Count);
        Assert.Equal(Today.AddDays(-3650), windows[^1].From);
    }

    [Fact]
    public void the_google_query_of_a_window_asks_for_the_news_between_its_dates()
    {
        Assert.Equal(
            "\"Cosapi\" after:2026-10-03 before:2027-01-03",
            NewsDateWindows.GoogleQuery("\"Cosapi\"", (new DateOnly(2026, 10, 3), Today)));
    }

    [Fact]
    public void the_articles_are_taken_from_every_window_in_turn_and_the_ones_that_mention_the_subject_first()
    {
        var windows = NewsDateWindows.Split(Today, lookbackDays: 365, windowDays: 92);
        var articles = new (string Name, DateTimeOffset? Date, bool Mentions)[]
        {
            ("recent-1", new DateTimeOffset(2026, 12, 30, 0, 0, 0, TimeSpan.Zero), true),
            ("recent-2", new DateTimeOffset(2026, 12, 20, 0, 0, 0, TimeSpan.Zero), true),
            ("recent-no-mention", new DateTimeOffset(2026, 12, 31, 0, 0, 0, TimeSpan.Zero), false),
            ("old-1", new DateTimeOffset(2026, 2, 15, 0, 0, 0, TimeSpan.Zero), true),
            ("undated", null, true),
        };

        var ordered = NewsDateWindows.Interleave(articles, windows, article => article.Date, article => article.Mentions)
            .Select(article => article.Name);

        Assert.Equal(["recent-1", "old-1", "undated", "recent-2", "recent-no-mention"], ordered);
    }
}
