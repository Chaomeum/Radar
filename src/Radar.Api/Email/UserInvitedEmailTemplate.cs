using System.Globalization;
using System.Text;
using Radar.Api.Infrastructure.Security;
using static Radar.Api.Email.EmailLayout;

namespace Radar.Api.Email;

/// <summary>The Spanish email that tells a person they can now sign in to the portal. It links only to the portal and carries no credentials.</summary>
public sealed class UserInvitedEmailTemplate : IEmailTemplate<UserInvited>
{
    private const string Title = "Ya tiene acceso a Radar";
    private const string Action = "Abrir Radar";
    private const string Footer = "Mensaje autom\u00E1tico de Radar; no responda a este correo. Si no esperaba este mensaje, ign\u00F3relo o consulte a su administrador.";

    /// <inheritdoc />
    public EmailContent Build(UserInvited notification, string portalBaseUrl)
    {
        ArgumentNullException.ThrowIfNull(notification);
        ArgumentNullException.ThrowIfNull(portalBaseUrl);
        var home = $"{portalBaseUrl.TrimEnd('/')}/";
        var role = RoleName(notification.Role);
        var lead = $"{notification.DisplayName}, un administrador le dio acceso al portal de Radar con el perfil de {role}.";
        const string how = "Para entrar, inicie sesi\u00F3n con la cuenta asociada a este correo. No necesita ninguna contrase\u00F1a de Radar.";
        var reason = $"Recibe este correo porque su direcci\u00F3n ({notification.Recipient}) fue registrada como usuario de Radar.";

        var text = new StringBuilder()
            .AppendLine(Title).AppendLine(lead).AppendLine().AppendLine(how).AppendLine()
            .AppendLine(CultureInfo.InvariantCulture, $"{Action}: {home}").AppendLine()
            .AppendLine("--").AppendLine(reason).AppendLine(Footer)
            .ToString();
        var body = $"<p style=\"margin:0 0 12px;font-size:15px;line-height:22px\">{Encode(lead)}</p>"
            + $"<p style=\"margin:0;font-size:14px;line-height:22px\">{Encode(how)}</p>"
            + Button(home, Action)
            + $"<p style=\"margin:0 0 16px;color:{Muted};font-size:12px;word-break:break-all\">Si el bot\u00F3n no funciona, copie este enlace en su navegador: {Anchor(home, home)}</p>";
        return new EmailContent("Radar: ya tiene acceso al portal", text, Render(Title, lead, body, reason, Footer));
    }

    private static string RoleName(string role) => role switch
    {
        PortalRoles.Admin => "administrador",
        PortalRoles.Operator => "operador",
        PortalRoles.Client => "cliente",
        _ => role,
    };
}
