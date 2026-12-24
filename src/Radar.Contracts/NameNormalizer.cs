using System.Globalization;
using System.Text;

namespace Radar.Contracts;

/// <summary>
/// Normalizes names so that accents, punctuation, word order and legal forms do not hide a match:
/// "Constructora Andina S.A.C." and "CONSTRUCTORA ANDINA SAC" both become "CONSTRUCTORA ANDINA".
/// </summary>
public static class NameNormalizer
{
    private static readonly HashSet<string> LegalForms = new(StringComparer.Ordinal)
    {
        "SAC", "SAA", "SA", "SRL", "EIRL", "SCRL", "SAS", "SPA", "SL", "SLU", "SAU",
        "LTD", "LTDA", "LLC", "LLP", "LP", "PLC", "INC", "CORP", "CORPORATION", "CO", "COMPANY", "LIMITED",
        "GMBH", "AG", "BV", "NV", "CIA", "JSC", "PJSC", "OJSC", "CJSC", "OOO", "FZE", "FZCO", "FZC", "PTE", "PTY",
    };

    private static readonly string[][] LegalPhrases =
    [
        .. new[]
        {
            "SOCIEDAD COMERCIAL DE RESPONSABILIDAD LIMITADA",
            "EMPRESA INDIVIDUAL DE RESPONSABILIDAD LIMITADA",
            "SOCIEDAD DE RESPONSABILIDAD LIMITADA",
            "SOCIEDAD POR ACCIONES SIMPLIFICADA",
            "SOCIEDAD ANONIMA CERRADA",
            "SOCIEDAD ANONIMA ABIERTA",
            "SOCIEDAD ANONIMA",
            "SOCIEDAD CIVIL",
            "S DE RL DE CV",
            "SA DE CV",
            "S DE RL",
            "DE CV",
            "Y COMPANIA",
            "Y CIA",
            "AND CO",
            "CO LTD",
            "PTY LTD",
            "PTE LTD",
        }
        .Select(phrase => phrase.Split(' '))
        .OrderByDescending(tokens => tokens.Length),
    ];

    private static readonly HashSet<string> LegalPhraseSet = new(LegalPhrases.Select(tokens => string.Join(' ', tokens)), StringComparer.Ordinal);

    /// <summary>Uppercase, without accents or punctuation; dots are dropped so "S.A.C." becomes "SAC".</summary>
    public static string Basic(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return string.Empty;
        }

        var decomposed = text.Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);
        var pendingSpace = false;
        foreach (var c in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark || c is '.' or '\'' or '’' or '`' or '´')
            {
                continue;
            }

            if (char.IsLetterOrDigit(c))
            {
                if (pendingSpace && builder.Length > 0)
                {
                    builder.Append(' ');
                }

                pendingSpace = false;
                builder.Append(char.ToUpperInvariant(c));
            }
            else
            {
                pendingSpace = true;
            }
        }

        return builder.ToString();
    }

    /// <summary>The tokens of <see cref="Basic"/>.</summary>
    public static string[] Tokens(string? text)
    {
        var basic = Basic(text);
        return basic.Length == 0 ? [] : basic.Split(' ');
    }

    /// <summary>Normalized name to compare; for companies the trailing legal forms are removed.</summary>
    public static string Normalize(string? name, SubjectType type)
    {
        var tokens = Tokens(name).ToList();
        if (type == SubjectType.Company && tokens.Count > 1)
        {
            tokens = JoinSingleLetters(tokens);
            StripTrailingLegalForms(tokens);
        }

        return string.Join(' ', tokens);
    }

    /// <summary>The name as written, without the trailing legal form, to search it in the news.</summary>
    public static string DisplayCore(string name, SubjectType type)
    {
        ArgumentNullException.ThrowIfNull(name);
        var raw = name.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).ToList();
        var original = string.Join(' ', raw);
        if (type != SubjectType.Company)
        {
            return original;
        }

        var changed = true;
        while (changed && raw.Count > 1)
        {
            changed = false;
            for (var size = Math.Min(6, raw.Count - 1); size >= 1; size--)
            {
                if (IsLegalTail(Tokens(string.Join(' ', raw.GetRange(raw.Count - size, size)))))
                {
                    raw.RemoveRange(raw.Count - size, size);
                    changed = true;
                    break;
                }
            }
        }

        var core = string.Join(' ', raw).TrimEnd(',', ';', '-', '–', '(', '/', '&', ' ');
        return core.Length == 0 ? original : core;
    }

    private static bool IsLegalTail(string[] tokens)
    {
        if (tokens.Length == 0)
        {
            return true;
        }

        var joined = JoinSingleLetters([.. tokens]);
        return (joined.Count == 1 && LegalForms.Contains(joined[0])) || LegalPhraseSet.Contains(string.Join(' ', joined));
    }

    private static List<string> JoinSingleLetters(List<string> tokens)
    {
        var result = new List<string>(tokens.Count);
        var run = new StringBuilder();
        var runLength = 0;

        void Flush()
        {
            if (runLength > 0)
            {
                result.Add(run.ToString());
            }

            run.Clear();
            runLength = 0;
        }

        foreach (var token in tokens)
        {
            if (token.Length == 1 && char.IsLetter(token[0]))
            {
                run.Append(token);
                runLength++;
            }
            else
            {
                Flush();
                result.Add(token);
            }
        }

        Flush();
        return result;
    }

    private static void StripTrailingLegalForms(List<string> tokens)
    {
        var changed = true;
        while (changed && tokens.Count > 1)
        {
            changed = false;
            foreach (var phrase in LegalPhrases)
            {
                if (tokens.Count > phrase.Length && EndsWith(tokens, phrase))
                {
                    tokens.RemoveRange(tokens.Count - phrase.Length, phrase.Length);
                    changed = true;
                    break;
                }
            }

            if (!changed && tokens.Count > 1 && LegalForms.Contains(tokens[^1]))
            {
                tokens.RemoveAt(tokens.Count - 1);
                changed = true;
            }
        }
    }

    private static bool EndsWith(List<string> tokens, string[] phrase)
    {
        var offset = tokens.Count - phrase.Length;
        for (var i = 0; i < phrase.Length; i++)
        {
            if (!string.Equals(tokens[offset + i], phrase[i], StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }
}
