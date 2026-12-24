using System.Globalization;
using Radar.Contracts;

namespace Radar.Execution.Evidences;

/// <summary>The blob path and content type of each evidence: <c>&lt;tenant&gt;/&lt;yyyy&gt;/&lt;MM&gt;/&lt;resultId&gt;-&lt;n&gt;.&lt;ext&gt;</c>.</summary>
public static class EvidencePaths
{
    public static string For(EvidenceLocation location, string kind)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(location.Index, 1);
        var at = location.CapturedAt.UtcDateTime;
        return string.Create(
            CultureInfo.InvariantCulture,
            $"{Folder(location.TenantCode)}/{at:yyyy}/{at:MM}/{location.ResultId:D}-{location.Index}.{Extension(kind)}");
    }

    public static string Extension(string kind) => kind switch
    {
        EvidenceKinds.Screenshot => "png",
        EvidenceKinds.Pdf => "pdf",
        EvidenceKinds.Html => "html",
        _ => "bin",
    };

    public static string ContentType(string kind) => kind switch
    {
        EvidenceKinds.Screenshot => "image/png",
        EvidenceKinds.Pdf => "application/pdf",
        EvidenceKinds.Html => "text/html; charset=utf-8",
        _ => "application/octet-stream",
    };

    /// <summary>The tenant code as a safe folder name: lowercase letters, digits and dashes.</summary>
    internal static string Folder(string tenantCode) => EvidenceFolders.Of(tenantCode);
}
