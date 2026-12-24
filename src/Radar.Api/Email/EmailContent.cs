namespace Radar.Api.Email;

/// <summary>The content of an email: subject, plain text and HTML.</summary>
/// <param name="Subject">Subject.</param>
/// <param name="Text">Plain text body.</param>
/// <param name="Html">HTML body.</param>
public sealed record EmailContent(string Subject, string Text, string Html);
