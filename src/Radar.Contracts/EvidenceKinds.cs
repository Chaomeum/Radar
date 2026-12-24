namespace Radar.Contracts;

/// <summary>Kinds of evidence and their file types.</summary>
public static class EvidenceKinds
{
    public const string Screenshot = "Screenshot";
    public const string Pdf = "Pdf";
    public const string Html = "Html";

    public static string ContentType(string kind) => kind switch
    {
        Screenshot => "image/png",
        Pdf => "application/pdf",
        Html => "text/html; charset=utf-8",
        _ => "application/octet-stream",
    };

    public static string Extension(string kind) => kind switch
    {
        Screenshot => "png",
        Pdf => "pdf",
        Html => "html",
        _ => "bin",
    };
}
