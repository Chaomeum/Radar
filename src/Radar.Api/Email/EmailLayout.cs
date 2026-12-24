using System.Net;

namespace Radar.Api.Email;

/// <summary>The corporate frame shared by every email of Radar (header, title, preheader, footer) and its building blocks. Every value that reaches the HTML is encoded here.</summary>
public static class EmailLayout
{
    /// <summary>Main text colour.</summary>
    public const string Ink = "#2e2e38";

    /// <summary>Secondary text colour.</summary>
    public const string Muted = "#747480";

    /// <summary>Colour of the separators.</summary>
    public const string Line = "#e7e7ea";

    /// <summary>Background of the page.</summary>
    public const string Page = "#f6f6fa";

    private const string Brand = "Radar";
    private const string Owner = "EY Forensic";

    /// <summary>Wraps a body in the frame. The preheader is the hidden first text of the body: mail clients show it next to the subject in the inbox.</summary>
    /// <param name="title">Heading of the email.</param>
    /// <param name="preheader">Text shown next to the subject in the inbox.</param>
    /// <param name="body">HTML of the body; the caller encodes what it contains.</param>
    /// <param name="reason">Why the recipient gets the email; left out when null.</param>
    /// <param name="footer">Closing note.</param>
    /// <returns>The complete HTML document.</returns>
    public static string Render(string title, string preheader, string body, string? reason, string footer) =>
        $"<!doctype html><html lang=\"es\"><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width,initial-scale=1\"><title>{Encode(title)}</title></head><body style=\"margin:0;padding:0;background:{Page};font-family:Arial,Helvetica,sans-serif;color:{Ink}\">"
        + $"<div style=\"display:none;max-height:0;max-width:0;overflow:hidden;opacity:0;mso-hide:all;font-size:1px;line-height:1px;color:{Page}\">{Encode(preheader)}</div>"
        + $"<table role=\"presentation\" width=\"100%\" cellpadding=\"0\" cellspacing=\"0\" bgcolor=\"{Page}\"><tr><td align=\"center\" style=\"padding:24px 12px\">"
        + "<table role=\"presentation\" width=\"600\" cellpadding=\"0\" cellspacing=\"0\" style=\"width:100%;max-width:600px;background:#ffffff;border-radius:6px\">"
        + $"<tr><td bgcolor=\"{Ink}\" style=\"background:{Ink};padding:16px 24px;border-bottom:4px solid #ffe600;border-radius:6px 6px 0 0;color:#ffe600;font-size:18px;font-weight:bold\">{Brand} <span style=\"color:#ffffff;font-size:12px;font-weight:normal;padding-left:6px\">{Owner}</span></td></tr>"
        + "<tr><td style=\"padding:24px\">"
        + $"<h1 style=\"font-size:20px;line-height:26px;margin:0 0 12px;color:{Ink}\">{Encode(title)}</h1>"
        + body
        + $"<p style=\"margin:0;padding-top:16px;border-top:1px solid {Line};font-size:12px;line-height:18px;color:{Muted}\">{(reason is null ? string.Empty : Encode(reason) + "<br>")}{Encode(footer)}</p>"
        + "</td></tr></table></td></tr></table></body></html>";

    /// <summary>A link, with its text and address encoded.</summary>
    /// <param name="link">Address.</param>
    /// <param name="label">Text.</param>
    /// <returns>The anchor.</returns>
    public static string Anchor(string link, string label) => $"<a href=\"{Encode(link)}\" style=\"color:{Ink}\">{Encode(label)}</a>";

    /// <summary>A call-to-action button.</summary>
    /// <param name="link">Address.</param>
    /// <param name="label">Text.</param>
    /// <returns>The button.</returns>
    public static string Button(string link, string label) =>
        "<table role=\"presentation\" cellpadding=\"0\" cellspacing=\"0\" style=\"margin:24px 0\"><tr>"
        + $"<td bgcolor=\"#ffe600\" style=\"background:#ffe600;border-radius:4px\"><a href=\"{Encode(link)}\" style=\"display:inline-block;padding:12px 22px;color:{Ink};font-size:14px;font-weight:bold;text-decoration:none\">{Encode(label)}</a></td>"
        + "</tr></table>";

    /// <summary>Encodes a value for HTML.</summary>
    /// <param name="value">Text, possibly from a user.</param>
    /// <returns>The encoded text.</returns>
    public static string Encode(string value) => WebUtility.HtmlEncode(value);
}
