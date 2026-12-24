using System.Text;

namespace Radar.Contracts;

/// <summary>
/// The folder of a tenant in the evidence storage: every evidence of a tenant lives under <c>{folder}/</c>, so the
/// workers (C# and Python) write there and the API refuses a blob path outside the folder of the tenant of the search.
/// </summary>
public static class EvidenceFolders
{
    /// <summary>The tenant code as a safe folder name: lowercase ASCII letters, digits and dashes; <c>unknown</c> when nothing is left.</summary>
    public static string Of(string tenantCode)
    {
        ArgumentNullException.ThrowIfNull(tenantCode);
        var folder = new StringBuilder(tenantCode.Length);
        foreach (var character in tenantCode.Trim().ToLowerInvariant())
        {
            folder.Append(char.IsAsciiLetterOrDigit(character) ? character : '-');
        }

        var value = folder.ToString().Trim('-');
        return value.Length == 0 ? "unknown" : value;
    }

    /// <summary>Whether <paramref name="blobPath"/> is a relative path inside the folder of <paramref name="tenantCode"/>.</summary>
    public static bool Contains(string tenantCode, string? blobPath)
    {
        if (string.IsNullOrWhiteSpace(blobPath) || blobPath.Contains("..", StringComparison.Ordinal) || blobPath.Contains('\\', StringComparison.Ordinal))
        {
            return false;
        }

        return blobPath.StartsWith(Of(tenantCode) + "/", StringComparison.Ordinal);
    }
}
