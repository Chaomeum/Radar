using System.Globalization;
using System.Text;

namespace Radar.Api.Suppliers;

/// <summary>Matches free text against a closed list of codes and their Spanish names.</summary>
internal static class Catalog
{
    /// <summary>Folds a text to lower case letters and digits without accents, so an accented and a plain spelling are the same.</summary>
    internal static string Fold(string? value) =>
        new([.. (value ?? string.Empty).Normalize(NormalizationForm.FormD)
            .Where(c => char.IsLetterOrDigit(c) && CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
            .Select(char.ToLowerInvariant)]);

    internal static string? Match(string? value, IReadOnlyList<string> codes, Func<string, string> label)
    {
        var folded = Fold(value);
        return folded.Length == 0 ? null : codes.FirstOrDefault(code => Fold(code) == folded || Fold(label(code)) == folded);
    }
}
