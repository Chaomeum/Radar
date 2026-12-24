namespace Radar.Contracts;

/// <summary>Tax ID rules shared by the API (when it plans the searches) and the workers.</summary>
public static class TaxIds
{
    /// <summary>Checksum code of the Peruvian RUC, used in <c>sources.settings.taxIdChecksum</c>.</summary>
    public const string PeruRuc = "pe-ruc";

    private static readonly int[] RucWeights = [5, 4, 3, 2, 7, 6, 5, 4, 3, 2];
    private static readonly string[] RucPrefixes = ["10", "15", "16", "17", "20"];

    /// <summary>Removes spaces, dashes, dots and slashes, and converts to uppercase.</summary>
    public static string? Normalize(string? taxId)
    {
        if (string.IsNullOrWhiteSpace(taxId))
        {
            return null;
        }

        var normalized = new string([.. taxId.Where(c => !char.IsWhiteSpace(c) && c is not '-' and not '.' and not '/').Select(char.ToUpperInvariant)]);
        return normalized.Length == 0 ? null : normalized;
    }

    /// <summary>Validates a tax ID with a known checksum; unknown checksum codes are rejected.</summary>
    public static bool IsValid(string checksum, string? taxId) => checksum switch
    {
        PeruRuc => IsValidPeruRuc(taxId),
        _ => false,
    };

    /// <summary>Peruvian RUC: 11 digits, a known prefix and the modulo 11 check digit.</summary>
    public static bool IsValidPeruRuc(string? ruc)
    {
        if (ruc is not { Length: 11 } || !ruc.All(char.IsAsciiDigit) || !RucPrefixes.Contains(ruc[..2]))
        {
            return false;
        }

        var sum = 0;
        for (var i = 0; i < RucWeights.Length; i++)
        {
            sum += (ruc[i] - '0') * RucWeights[i];
        }

        var check = 11 - (sum % 11);
        check = check switch
        {
            10 => 0,
            11 => 1,
            _ => check,
        };

        return ruc[10] - '0' == check;
    }
}
