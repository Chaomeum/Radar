namespace Radar.Api.Domain.Screening;

/// <summary>Evidence used by audited connectors. A document match alone does not certify identity.</summary>
public static class IdentityEvidence
{
    public const string NameOnly = "NameOnly";
    public const string DocumentMatch = "DocumentMatch";
    public const string Insufficient = "Insufficient";

    public static string? For(string source, string? matchedName, string? matchedDocument) => source switch
    {
        "OFAC" when !string.IsNullOrWhiteSpace(matchedDocument) => DocumentMatch,
        "OFAC" or "FINRA" or "WBDEBARRED" => string.IsNullOrWhiteSpace(matchedName) ? Insufficient : NameOnly,
        _ => null,
    };

    public static bool NeedsReview(string? evidence) => evidence is NameOnly or Insufficient;
}
