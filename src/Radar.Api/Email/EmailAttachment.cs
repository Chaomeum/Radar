namespace Radar.Api.Email;

/// <summary>A file attached to an email.</summary>
/// <param name="FileName">Name shown to the recipient.</param>
/// <param name="ContentType">MIME type.</param>
/// <param name="Content">The bytes of the file.</param>
public sealed record EmailAttachment(string FileName, string ContentType, byte[] Content);
