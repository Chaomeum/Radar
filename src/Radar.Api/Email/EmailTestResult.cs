namespace Radar.Api.Email;

/// <summary>The outcome of the test email.</summary>
/// <param name="Succeeded">The provider accepted the email.</param>
/// <param name="Recipient">Address the email went to; null when there was nobody to send it to.</param>
/// <param name="Issue">Why it was not sent: an <see cref="EmailConfigurationIssue"/> name, <c>NoRecipients</c> or <c>ProviderFailed</c>; null when it was sent.</param>
/// <param name="Error">Fixed English description of the failure, never a provider message or a secret; null when it was sent.</param>
public sealed record EmailTestResult(bool Succeeded, string? Recipient, string? Issue, string? Error);
