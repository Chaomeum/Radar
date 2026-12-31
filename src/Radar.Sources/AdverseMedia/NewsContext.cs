using Radar.Contracts;
using Radar.Sources.Classification;

namespace Radar.Sources.AdverseMedia;

/// <summary>Attribution guard for keyword classifications. Never infer the outcome of another publication.</summary>
internal static class NewsContext
{
    public static string? ReviewReason(RiskClassificationRequest request, RiskClassification result)
    {
        if (result.ClassifierVersion != TaxonomyRiskClassifier.ClassifierVersion || !result.IsAboutSubject || !result.IsAdverse)
        {
            return null;
        }

        var subject = request.Subject;
        var names = new[] { NameNormalizer.Basic(subject.Name), NameNormalizer.Normalize(subject.Name, subject.Type) }
            .Where(name => name.Length > 0).Distinct(StringComparer.Ordinal).ToArray();
        var reports = false;
        var acquitted = false;
        var negated = false;
        var adverse = false;
        foreach (var fragment in request.Article.Snippets.Prepend(request.Article.Title))
        {
            var text = $" {NameNormalizer.Basic(fragment)} ";
            foreach (var name in names)
            {
                var signals = TextLanguage.MatchSpanishContext(text, name);
                reports |= signals.Reports;
                acquitted |= signals.Acquitted;
                negated |= signals.Negated;
                adverse |= signals.Adverse;
            }
        }

        if (negated || (reports && acquitted) || (adverse && (reports || acquitted)))
        {
            return "ConflictingOrNegated";
        }

        if (acquitted)
        {
            return "Acquittal";
        }

        if (reports)
        {
            return "Complainant";
        }

        return result.Involvement == Involvements.Mentioned ? "MentionOnly" : null;
    }
}
