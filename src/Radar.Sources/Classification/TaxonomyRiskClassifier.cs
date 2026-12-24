using Radar.Contracts;
using Radar.Sources.Matching;

namespace Radar.Sources.Classification;

/// <summary>
/// Classifier without AI: looks for the terms of the risk taxonomy (stored in the database, with synonyms per language)
/// in the title and in the fragments that mention the subject, and infers the role of the subject from the verbs around it.
/// It is the default classifier and the fallback of the Azure AI Foundry one.
/// </summary>
public sealed class TaxonomyRiskClassifier : IRiskClassifier
{
    public const string ClassifierVersion = "taxonomy-v2";

    /// <summary>Below this relevance the article is not considered to be about the subject.</summary>
    public const decimal AboutSubjectThreshold = 0.5m;

    private const int MaxQuoteLength = 300;

    /// <summary>Category 14: only counts when no category of a conduct was found.</summary>
    internal const string CatchAllCategory = "OtherAdverse";

    // Reported in addition to the conduct (4) or not a conduct (5), so they do not displace category 14.
    private static readonly HashSet<string> NonConductCategories = new(StringComparer.Ordinal) { "Litigation", "GovernmentPepLinks", CatchAllCategory };

    // Word beginnings, uppercase and without accents, in order of precedence. As in the prompt foundry-v1, a sanctioned or
    // disqualified subject counts as Sentenced.
    private static readonly (string Involvement, string[] Cues)[] InvolvementCues =
    [
        (Involvements.Sentenced, ["CONDENAD", "SENTENCIAD", "CULPABLE", "SANCIONAD", "SANCIONO", "SANCIONAN", "MULTAD", "MULTO", "INHABILITAD", "CONVICTED", "SENTENCED", "GUILTY", "SANCTIONED", "FINED", "DEBARRED"]),
        (Involvements.Accused, ["ACUSA", "IMPUTA", "PROCESAD", "DEMANDAD", "QUERELLA", "ACCUSE", "CHARGED", "INDICTED", "SUED"]),
        (Involvements.Investigated, ["INVESTIGA", "PESQUISA", "ALLANA", "FISCALIA", "DETENID", "CAPTURAD", "ARREST", "PROBE", "RAID", "INQUIRY"]),
        (Involvements.Victim, ["VICTIMA", "VICTIM", "ESTAFAD", "AGRAVIAD", "DEFRAUDAD", "PERJUDICAD", "ATENTADO", "ATAQUE", "ATACAD", "AGREDID", "ATTACK"]),
    ];

    // The subject may be the one who condemns or reports, or the target of the attack being condemned, so these
    // only count when nothing else, victim cues included, explains the note.
    private static readonly (string Involvement, string[] Cues)[] AmbiguousInvolvementCues =
    [
        (Involvements.Sentenced, ["CONDENAN"]),
        (Involvements.Accused, ["DENUNCIA"]),
    ];

    // The subject speaks about crime in general without being its agent: a mere mention, not involvement. Each cue is a
    // sequence of word beginnings (uppercase, without accents). They only replace weak signals: no cue or an ambiguous one.
    private static readonly string[][] SpeechCues =
    [
        ["CERO", "TOLERANCIA"], ["COMBATIR"], ["COMBATE"], ["COMBATIENDO"], ["LUCHA", "CONTRA"], ["LUCHAR", "CONTRA"], ["CONDENO"], ["RECHAZO"], ["RECHAZA"],
        ["ZERO", "TOLERANCE"], ["COMBAT"], ["FIGHT", "AGAINST"], ["FIGHTING"], ["CRACK", "DOWN"], ["CONDEMNED"], ["CONDEMNS"], ["REJECTED"], ["REJECTS"], ["VOWED"], ["VOWS"],
    ];

    public string Version => ClassifierVersion;

    public Task<RiskClassification> ClassifyAsync(RiskClassificationRequest request, CancellationToken cancellationToken) =>
        Task.FromResult(Classify(request));

    /// <summary>Classifies synchronously; <paramref name="fallbackReason"/> is set when it replaces another classifier.</summary>
    public static RiskClassification Classify(RiskClassificationRequest request, string? fallbackReason = null)
    {
        ArgumentNullException.ThrowIfNull(request);

        var fragments = new List<string>(request.Article.Snippets.Count + 1) { request.Article.Title };
        fragments.AddRange(request.Article.Snippets);
        var tokenized = fragments.Select(NameNormalizer.Tokens).ToList();

        var relevance = SubjectMentionScorer.Score(request.Subject.Name, request.Subject.Type, string.Join('\n', fragments));
        var involvement = DetectInvolvement(tokenized);
        var language = TermLanguage(request);

        var found = new List<(RiskCategoryDescriptor Category, List<string> Terms, int Fragment)>();
        foreach (var category in request.Categories)
        {
            var terms = new List<string>();
            var fragment = -1;
            foreach (var term in category.Terms)
            {
                if (language is not null && !string.Equals(term.Language, language, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var termTokens = NameNormalizer.Tokens(term.Term);
                var index = termTokens.Length == 0 ? -1 : tokenized.FindIndex(tokens => ContainsTerm(tokens, termTokens));
                if (index >= 0 && !terms.Contains(term.Term, StringComparer.OrdinalIgnoreCase))
                {
                    terms.Add(term.Term);
                    fragment = fragment < 0 ? index : fragment;
                }
            }

            if (terms.Count > 0)
            {
                found.Add((category, terms, fragment));
            }
        }

        if (found.Exists(item => !NonConductCategories.Contains(item.Category.Code)))
        {
            found.RemoveAll(item => item.Category.Code == CatchAllCategory);
        }

        var categories = found
            .Select(item => new RiskCategoryAssessment(item.Category.Code, SeverityFor(item.Category, involvement)))
            .ToList();
        // PEP and government links, litigation and the catch-all stay as findings, but they are not conduct.
        var isAdverse = found.Exists(item => !NonConductCategories.Contains(item.Category.Code)) && involvement != Involvements.Victim;
        var mostSevere = found.OrderByDescending(item => Severities.Rank(SeverityFor(item.Category, involvement))).FirstOrDefault();

        return new RiskClassification
        {
            IsAboutSubject = relevance >= AboutSubjectThreshold,
            Relevance = relevance,
            IsAdverse = isAdverse,
            Categories = categories,
            Involvement = involvement,
            Summary = Summarize(found.Select(item => (item.Category.Name, item.Terms)).ToList(), involvement, isAdverse),
            EvidenceQuote = mostSevere.Category is null ? null : SubjectMentionScorer.Shorten(fragments[mostSevere.Fragment], MaxQuoteLength),
            ClassifierVersion = ClassifierVersion,
            FallbackReason = fallbackReason,
        };
    }

    /// <summary>
    /// The term must appear as whole words; its last word may carry a short ending ("soborno" finds "sobornos",
    /// "lavado de activos" finds "lavado de activos"): up to three letters when it has six or more, "s"/"es" when shorter.
    /// </summary>
    internal static bool ContainsTerm(string[] tokens, string[] term)
    {
        for (var start = 0; start + term.Length <= tokens.Length; start++)
        {
            var matches = true;
            for (var i = 0; i < term.Length && matches; i++)
            {
                matches = i == term.Length - 1
                    ? MatchesWithEnding(tokens[start + i], term[i])
                    : string.Equals(tokens[start + i], term[i], StringComparison.Ordinal);
            }

            if (matches)
            {
                return true;
            }
        }

        return false;
    }

    private static bool MatchesWithEnding(string token, string term)
    {
        if (string.Equals(token, term, StringComparison.Ordinal))
        {
            return true;
        }

        if (!token.StartsWith(term, StringComparison.Ordinal))
        {
            return false;
        }

        var ending = token.AsSpan(term.Length);
        return term.Length >= 6 ? ending.Length <= 3 : term.Length >= 4 && (ending is "S" or "ES");
    }

    /// <summary>
    /// The language whose terms are looked for: the one of the article, so that an English term does not match a Spanish
    /// word that starts like it ("minister" in "Ministerio"). Null (all the terms) when the article has no language or the
    /// taxonomy has no term in it.
    /// </summary>
    private static string? TermLanguage(RiskClassificationRequest request)
    {
        var language = request.Article.Language;
        if (string.IsNullOrWhiteSpace(language))
        {
            return null;
        }

        return request.Categories.Any(category => category.Terms.Any(term => string.Equals(term.Language, language, StringComparison.OrdinalIgnoreCase)))
            ? language
            : null;
    }

    private static string DetectInvolvement(List<string[]> tokenized)
    {
        var speech = tokenized.Any(tokens => SpeechCues.Any(cue => ContainsCue(tokens, cue)));
        foreach (var (involvement, cues) in speech ? InvolvementCues : InvolvementCues.Concat(AmbiguousInvolvementCues))
        {
            if (tokenized.Any(tokens => tokens.Any(token => cues.Any(cue => token.StartsWith(cue, StringComparison.Ordinal)))))
            {
                return involvement;
            }
        }

        return Involvements.Mentioned;
    }

    private static bool ContainsCue(string[] tokens, string[] cue)
    {
        for (var start = 0; start + cue.Length <= tokens.Length; start++)
        {
            var matches = true;
            for (var i = 0; i < cue.Length && matches; i++)
            {
                matches = tokens[start + i].StartsWith(cue[i], StringComparison.Ordinal);
            }

            if (matches)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// The default severity of the category. A conduct category of a subject only mentioned is Low; the other categories
    /// are one level lower.
    /// </summary>
    private static string SeverityFor(RiskCategoryDescriptor category, string involvement)
    {
        var severity = Severities.Rank(category.DefaultSeverity) switch
        {
            3 => Severities.High,
            1 => Severities.Low,
            _ => Severities.Medium,
        };

        if (involvement != Involvements.Mentioned)
        {
            return severity;
        }

        return severity == Severities.High && NonConductCategories.Contains(category.Code) ? Severities.Medium : Severities.Low;
    }

    private static string Summarize(List<(string Name, List<string> Terms)> found, string involvement, bool isAdverse)
    {
        if (found.Count == 0)
        {
            return "No risk taxonomy terms were found.";
        }

        var names = string.Join(", ", found.Select(item => item.Name));
        var terms = string.Join(", ", found.SelectMany(item => item.Terms).Distinct(StringComparer.OrdinalIgnoreCase).Take(5).Select(term => $"'{term}'"));
        return isAdverse
            ? $"Note with terms of {names} ({InvolvementText(involvement)}). Terms: {terms}."
            : $"The subject appears as a victim in a note about {names}. Terms: {terms}.";
    }

    private static string InvolvementText(string involvement) => involvement switch
    {
        Involvements.Sentenced => "the subject is listed as sentenced",
        Involvements.Accused => "the subject is listed as accused or reported",
        Involvements.Investigated => "the subject is listed as investigated",
        Involvements.Victim => "the subject is listed as a victim",
        _ => "the subject is only mentioned",
    };
}
