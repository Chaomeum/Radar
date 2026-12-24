namespace Radar.Contracts;

/// <summary>Why a search failed or was skipped.</summary>
public static class SearchErrorCodes
{
    public const string Timeout = "Timeout";
    public const string SourceUnavailable = "SourceUnavailable";
    public const string AntiBotChallenge = "AntiBotChallenge";
    public const string CaptchaRequired = "CaptchaRequired";
    public const string ConsultantIdentityRequired = "ConsultantIdentityRequired";
    public const string RateLimited = "RateLimited";
    public const string ParseError = "ParseError";
    public const string UnsupportedSource = "UnsupportedSource";
    public const string WorkerError = "WorkerError";
    public const string MissingTaxId = "MissingTaxId";
    public const string InvalidTaxId = "InvalidTaxId";
    public const string MissingCountry = "MissingCountry";
    public const string Expired = "Expired";
    public const string Cancelled = "Cancelled";
}
