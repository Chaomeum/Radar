using System.Globalization;
using Radar.Contracts;
using Radar.Sources.Web;

namespace Radar.Sources.AdverseMedia;

/// <summary>The evidence report of an adverse media search: the query, the editions queried and every article reviewed, with how it was classified.</summary>
internal static class AdverseMediaReport
{
    private const string ProviderName = "News providers";

    private static string InvolvementText(string? involvement) => involvement switch
    {
        Involvements.Accused => "Accused",
        Involvements.Investigated => "Investigated",
        Involvements.Sentenced => "Sentenced",
        Involvements.Victim => "Victim",
        Involvements.Mentioned => "Mentioned",
        _ => "–",
    };

    private static string Categories(AdverseMediaClassificationPayload? classification, Dictionary<string, string> names) => classification switch
    {
        null => "Not classified",
        { Categories.Count: 0 } => "–",
        _ => string.Join("; ", classification.Categories.Select(category =>
            $"{names.GetValueOrDefault(category.Code, category.Code)} ({category.Severity}{(category.Criterion is { } criterion ? ", " + criterion : string.Empty)})")),
    };

    private static string TextSourceText(AdverseMediaArticlePayload article) => article.TextSource switch
    {
        AdverseMediaTextSources.Full => "Full",
        AdverseMediaTextSources.Excerpt when article.FetchError is { } error => $"Excerpt ({FetchErrorText(error)})",
        AdverseMediaTextSources.Excerpt => "Excerpt",
        _ when article.FetchError is { } error => $"Not used ({FetchErrorText(error)})",
        _ => "–",
    };

    private static string FetchErrorText(string error) => error switch
    {
        WebFetchErrors.InvalidUrl => "no valid URL",
        WebFetchErrors.BlockedAddress => "non-public address",
        WebFetchErrors.NotHtml => "not HTML",
        WebFetchErrors.TooLarge => "page too large",
        WebFetchErrors.Timeout => "timed out",
        WebFetchErrors.TooManyRedirects => "too many redirects",
        WebFetchErrors.Connection => "no connection",
        AdverseMediaTextSources.SubjectNotInText => "the text does not mention the subject",
        _ when error.StartsWith("http_", StringComparison.Ordinal) => "HTTP " + error[5..],
        _ => error,
    };

    private static string DiscardText(string? reason) => reason switch
    {
        AdverseMediaDiscardReasons.SubjectNotMentioned => "Subject not mentioned",
        AdverseMediaDiscardReasons.ClassificationLimit => "Beyond the classification limit",
        _ => "–",
    };

    private static string YesNo(bool? value) => value switch
    {
        true => "Yes",
        false => "No",
        _ => "–",
    };

    internal static EvidenceReport Build(AdverseMediaPayload payload, Dictionary<string, string> names, DateTimeOffset now)
    {
        var report = new EvidenceReport("Search record – Adverse media", now)
            .Fields("Query", new Dictionary<string, string?>
            {
                ["Provider"] = string.Join(", ", payload.Editions.Select((edition, index) => NewsProviders.DisplayName(edition.Provider)).Distinct()) + " (RSS)",
                ["Search"] = payload.Query,
                ["Subject"] = payload.Subject.Name,
                ["Type"] = payload.Subject.Type == SubjectType.Person ? "Person" : "Company",
                ["Country"] = payload.Subject.Country,
                ["Maximum age"] = $"{payload.Settings.LookbackDays.ToString(CultureInfo.InvariantCulture)} days",
                ["Full text"] = YesNo(payload.Settings.FullText),
                ["Classifier"] = payload.Classifier,
                ["Excluded by article limit"] = payload.BeyondArticleLimit.ToString(CultureInfo.InvariantCulture),
                ["Excluded by classification limit"] = payload.BeyondClassificationLimit.ToString(CultureInfo.InvariantCulture),
                ["Excluded by finding limit"] = payload.BeyondFindingLimit.ToString(CultureInfo.InvariantCulture),
                ["Articles reviewed"] = payload.ArticlesFound.ToString(CultureInfo.InvariantCulture),
                ["Articles downloaded"] = payload.ArticlesDownloaded.ToString(CultureInfo.InvariantCulture),
                ["Articles discarded"] = payload.ArticlesDiscarded.ToString(CultureInfo.InvariantCulture),
                ["Articles classified"] = payload.ArticlesClassified.ToString(CultureInfo.InvariantCulture),
                ["Adverse facts"] = payload.AdverseCount.ToString(CultureInfo.InvariantCulture),
                ["Conduct facts"] = payload.ConductCount.ToString(CultureInfo.InvariantCulture),
                ["Government/PEP links"] = payload.GovernmentLinkCount.ToString(CultureInfo.InvariantCulture),
                ["Partial result"] = payload.IsPartial ? "Yes: some news queries failed (see Editions queried)" : "No",
            })
            .Table(
                "Editions queried",
                ["#", "Provider", "Country", "Market", "Language", "URL", "Pages", "Articles", "Error"],
                payload.Editions.Select((edition, index) => (IReadOnlyList<string?>)
                [
                    (index + 1).ToString(CultureInfo.InvariantCulture),
                    NewsProviders.DisplayName(edition.Provider),
                    edition.Country ?? "All",
                    edition.Market,
                    edition.Language,
                    edition.Url,
                    edition.Pages.ToString(CultureInfo.InvariantCulture),
                    edition.ArticleCount.ToString(CultureInfo.InvariantCulture),
                    edition.Error,
                ]),
                "No edition was queried.");

        report.Table(
            "Articles",
            ["Date", "Outlet", "Title", "Mention", "Text", "About the subject?", "Adverse?", "Categories", "Role", "Relevance", "Summary", "Classifier", "Finding", "Discard", "URL"],
            payload.Articles.Select(article => (IReadOnlyList<string?>)
            [
                article.PublishedAt?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                article.Outlet,
                article.Title,
                article.MentionScore.ToString("0.00", CultureInfo.InvariantCulture),
                TextSourceText(article),
                YesNo(article.Classification?.IsAboutSubject),
                YesNo(article.Classification?.IsAdverse),
                Categories(article.Classification, names),
                InvolvementText(article.Classification?.Involvement),
                article.Classification?.Relevance.ToString("0.00", CultureInfo.InvariantCulture),
                article.Classification?.Summary,
                article.Classification is null ? null : article.Classification.ClassifierVersion + (article.Classification.FallbackReason is { } reason ? $" (fallback: {reason})" : string.Empty),
                YesNo(article.IsFinding),
                DiscardText(article.DiscardReason),
                article.ResolvedUrl ?? article.Url,
            ]),
            $"{ProviderName} returned no news for the search.");

        report.Table(
            "Articles grouped by adverse fact",
            ["Fact", "Representative title", "Article URL"],
            payload.Facts.SelectMany((fact, index) => fact.Urls.Select(url => (IReadOnlyList<string?>)
            [
                (index + 1).ToString(CultureInfo.InvariantCulture),
                fact.Title,
                url,
            ])),
            "No adverse facts reported.");

        report.Table(
            "Appearances of reviewed articles",
            ["Edition", "Page", "Position", "Article URL"],
            payload.Articles.SelectMany(article => article.Appearances.Select(item => (IReadOnlyList<string?>)
            [
                item.Edition.ToString(CultureInfo.InvariantCulture),
                item.Page.ToString(CultureInfo.InvariantCulture),
                item.Position.ToString(CultureInfo.InvariantCulture),
                article.ResolvedUrl ?? article.Url,
            ])),
            "No appearances recorded.");

        return report.Paragraph(
            "Radar searches the name of the subject in Bing News and Google News, without keywords, in the editions of its country and language (in Peru, also restricted to gob.pe); results may vary between queries, and each canonical URL is reviewed once and repeated appearances are recorded separately. "
            + "For each article it downloads the page and sends the classifier only the sentences that mention the subject (up to 5 fragments of 400 characters). "
            + "If the page cannot be downloaded (paywall, block or error), the article is classified with its title and the excerpt of the provider. "
            + "Articles whose title, excerpt and text do not mention the subject are discarded without classifying. "
            + "A copy of the page of each adverse article is stored.");
    }
}
