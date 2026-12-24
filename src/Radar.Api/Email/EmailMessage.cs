namespace Radar.Api.Email;

/// <summary>An email ready to send.</summary>
/// <param name="Id">Id of the delivery; it identifies the message at the provider and names the file of the <c>File</c> provider.</param>
/// <param name="To">Recipient address.</param>
/// <param name="Subject">Subject.</param>
/// <param name="Text">Plain text body.</param>
/// <param name="Html">HTML body.</param>
/// <param name="Attachment">Optional file attached to the message.</param>
public sealed record EmailMessage(Guid Id, string To, string Subject, string Text, string Html, EmailAttachment? Attachment = null);
