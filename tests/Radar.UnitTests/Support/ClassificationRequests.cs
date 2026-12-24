using Radar.Contracts;
using Radar.Sources.Classification;

namespace Radar.UnitTests.Support;

/// <summary>Requests to the risk classifiers.</summary>
internal static class ClassificationRequests
{
    public static readonly ClassificationSubject Andina = new("Constructora Andina S.A.C.", SubjectType.Company, "PE", "20000000001");

    public static RiskCategoryDescriptor Category(int number, string code, string name, string defaultSeverity, params (string Language, string Term)[] terms) => new()
    {
        Number = number,
        Code = code,
        Name = name,
        Definition = name,
        DefaultSeverity = defaultSeverity,
        Terms = [.. terms.Select(term => new RiskTermDescriptor { Language = term.Language, Term = term.Term })],
    };

    public static RiskClassificationRequest For(
        ClassificationSubject subject,
        string title,
        IReadOnlyList<RiskCategoryDescriptor> categories,
        IReadOnlyList<string>? snippets = null,
        string? language = "es") => new()
        {
            ScreeningDate = new DateOnly(2026, 11, 30),
            Subject = subject,
            Article = new ClassificationArticle
            {
                Title = title,
                Outlet = "Diario Ejemplo",
                PublishedAt = new DateTimeOffset(2026, 10, 20, 0, 0, 0, TimeSpan.Zero),
                Url = "https://ejemplo.pe/nota",
                Language = language,
                Snippets = snippets ?? [],
            },
            Categories = categories,
        };
}
