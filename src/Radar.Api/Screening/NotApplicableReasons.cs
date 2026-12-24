namespace Radar.Api.Screening;

/// <summary>Stable codes for why a chosen source does not apply to a subject.</summary>
public static class NotApplicableReasons
{
    /// <summary>The source does not search this type of subject (person or company).</summary>
    public const string SubjectTypeNotSupported = "SubjectTypeNotSupported";

    /// <summary>The source covers another country than the subject's.</summary>
    public const string CountryMismatch = "CountryMismatch";
}
