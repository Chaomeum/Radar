using System.Globalization;
using System.Text;
using static Radar.Api.Email.EmailLayout;

namespace Radar.Api.Email;

/// <summary>The Spanish email that confirms the account is active after the first sign-in and tells what to do if it was not the person. It links only to the portal.</summary>
public sealed class UserFirstSignedInEmailTemplate : IEmailTemplate<UserFirstSignedIn>
{
    private const string Title = "Su cuenta de Radar est\u00E1 activa";
    private const string Action = "Abrir Radar";
    private const string Footer = "Mensaje autom\u00E1tico de Radar; no responda a este correo.";
    private static readonly CultureInfo Spanish = CultureInfo.GetCultureInfo("es-PE");

    /// <inheritdoc />
    public EmailContent Build(UserFirstSignedIn notification, string portalBaseUrl)
    {
        ArgumentNullException.ThrowIfNull(notification);
        ArgumentNullException.ThrowIfNull(portalBaseUrl);
        var home = $"{portalBaseUrl.TrimEnd('/')}/";
        var when = $"{notification.SignedInAt.UtcDateTime.ToString("dd/MM/yyyy HH:mm", Spanish)} (UTC)";
        var lead = $"{notification.DisplayName}, su cuenta de Radar qued\u00F3 activa: el {when} inici\u00F3 sesi\u00F3n por primera vez.";
        const string warning = "Si no fue usted quien inici\u00F3 sesi\u00F3n, avise de inmediato a su administrador de Radar.";
        var reason = $"Recibe este correo porque su direcci\u00F3n ({notification.Recipient}) es la de un usuario de Radar.";

        var text = new StringBuilder()
            .AppendLine(Title).AppendLine(lead).AppendLine().AppendLine(warning).AppendLine()
            .AppendLine(CultureInfo.InvariantCulture, $"{Action}: {home}").AppendLine()
            .AppendLine("--").AppendLine(reason).AppendLine(Footer)
            .ToString();
        var body = $"<p style=\"margin:0 0 12px;font-size:15px;line-height:22px\">{Encode(lead)}</p>"
            + $"<p style=\"margin:0;font-size:14px;line-height:22px\">{Encode(warning)}</p>"
            + Button(home, Action)
            + $"<p style=\"margin:0 0 16px;color:{Muted};font-size:12px;word-break:break-all\">Si el bot\u00F3n no funciona, copie este enlace en su navegador: {Anchor(home, home)}</p>";
        return new EmailContent("Radar: su cuenta est\u00E1 activa", text, Render(Title, lead, body, reason, Footer));
    }
}
