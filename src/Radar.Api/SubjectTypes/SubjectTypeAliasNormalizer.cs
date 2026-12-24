using System.Globalization;
using System.Text;

namespace Radar.Api.SubjectTypes;

/// <summary>The lenient key two subject type spellings are compared by: no diacritics, lower case, letters and digits only.</summary>
public static class SubjectTypeAliasNormalizer
{
    /// <summary>Normalizes a value (<c>Legal Entity</c> becomes <c>legalentity</c>).</summary>
    /// <param name="value">The incoming value or the alias.</param>
    /// <returns>The key; empty when the value has no letters or digits.</returns>
    public static string Normalize(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        var key = new StringBuilder(value.Length);
        foreach (var c in value.Normalize(NormalizationForm.FormD))
        {
            if (char.IsLetterOrDigit(c) && CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
            {
                key.Append(char.ToLowerInvariant(c));
            }
        }

        return key.ToString();
    }
}
