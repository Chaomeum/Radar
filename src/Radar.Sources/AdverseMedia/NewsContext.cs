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
                bool Has(string phrase) => text.Contains($" {name} {phrase} ", StringComparison.Ordinal);
                bool Before(string phrase) => text.Contains($" {phrase} {name} ", StringComparison.Ordinal);
                reports |= Has("DENUNCIA") || Has("DENUNCIO") || Has("PRESENTO UNA DENUNCIA") || Has("ES DENUNCIANTE");
                acquitted |= Has("FUE ABSUELTA") || Has("FUE ABSUELTO") || Has("HA SIDO ABSUELTA") || Has("HA SIDO ABSUELTO") ||
                    Before("ABSOLVIO A") || Before("ABSUELVE A");
                negated |= Has("NO FUE CONDENADA") || Has("NO FUE CONDENADO") || Has("NO FUE ABSUELTA") ||
                    Has("NO FUE ABSUELTO") || Has("NO ES INVESTIGADA") || Has("NO ES INVESTIGADO") ||
                    Has("NO FUE ACUSADA") || Has("NO FUE ACUSADO") || Has("NO FUE INVESTIGADA") || Has("NO FUE INVESTIGADO") ||
                    Before("NO ABSOLVIO A") || Before("NO ABSUELVE A");
                adverse |= Has("FUE CONDENADA") || Has("FUE CONDENADO") || Has("ES INVESTIGADA") || Has("ES INVESTIGADO") ||
                    Has("ES ACUSADA") || Has("ES ACUSADO") || Has("FUE DENUNCIADA") || Has("FUE DENUNCIADO");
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

    public static string Explain(string reason) => reason switch
    {
        "Acquittal" => "La nota informa de una absolución. Verifica el expediente antes de relacionarla con otros hallazgos.",
        "Complainant" => "El tercero aparece como denunciante. Verifica su rol antes de atribuirle la conducta.",
        "ConflictingOrNegated" => "La nota contiene una negación o señales de roles distintos. Revisa el contexto.",
        _ => "La mención del tercero y del término de riesgo requiere verificar quién realizó la conducta.",
    };
}
