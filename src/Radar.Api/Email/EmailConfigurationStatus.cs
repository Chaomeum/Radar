namespace Radar.Api.Email;

/// <summary>The diagnosis of the email configuration. It carries names of settings, never their values.</summary>
/// <param name="Issue">The code of the first problem found, or <see cref="EmailConfigurationIssue.Ready"/>.</param>
/// <param name="MissingSettings">Environment-variable names (<c>Radar__Email__FromAddress</c>) that are not set and are needed.</param>
public sealed record EmailConfigurationStatus(EmailConfigurationIssue Issue, IReadOnlyList<string> MissingSettings);
