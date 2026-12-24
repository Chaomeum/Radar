namespace Radar.Api.Email;

/// <summary>Why this installation can or cannot send email, as a stable code the portal turns into a message.</summary>
public enum EmailConfigurationIssue
{
    /// <summary>Configured with a real provider: emails are sent.</summary>
    Ready,

    /// <summary><c>Radar:Email:Enabled</c> is not true.</summary>
    NotEnabled,

    /// <summary><c>Radar:Email:Provider</c> is neither SendGrid nor File.</summary>
    UnknownProvider,

    /// <summary><c>Radar:Email:FromAddress</c> is empty.</summary>
    MissingFromAddress,

    /// <summary>The provider is SendGrid and <c>Radar:Email:SendGridApiKey</c> is empty.</summary>
    MissingApiKey,

    /// <summary>The provider is File (the default): emails are written as files, not sent.</summary>
    FileProvider,

    /// <summary>The provider is SendGrid and <c>Radar:Email:PortalBaseUrl</c> is not a public https URL, so the links of the emails would not open the portal.</summary>
    MissingPortalBaseUrl,
}
