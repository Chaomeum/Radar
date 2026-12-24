using System.Globalization;
using System.Text;
using Radar.Api.Domain.Monitoring;
using Radar.Api.Monitoring;
using static Radar.Api.Email.EmailLayout;

namespace Radar.Api.Email;

/// <summary>
/// The Spanish, corporate content of the monitoring email: subject, plain text and HTML, with the same words as the portal. It carries counts
/// and third-party names only (ADR 0007); its links open the run and the screenings in the portal, for the client of the run.
/// </summary>
public static class MonitoringEmailTemplate
{
    private const int MaxNames = 10;
    private const string Footer = "Mensaje autom\u00E1tico de Radar; no responda a este correo. Por seguridad no incluye el detalle de los hallazgos: est\u00E1 disponible en el portal para los usuarios autorizados.";
    private static readonly CultureInfo Spanish = CultureInfo.GetCultureInfo("es-PE");

    private enum Tone
    {
        Neutral,
        Amber,
        Red,
    }

    /// <summary>Builds the email of a finished run.</summary>
    /// <param name="clientName">Name of the client.</param>
    /// <param name="tenantCode">Code of the client, so the portal opens the links on that client.</param>
    /// <param name="data">The summary of the run.</param>
    /// <param name="portalBaseUrl">Absolute base URL of the portal, with its path prefix if any.</param>
    /// <param name="newMatches">New matches detected in the run; null leaves the executive summary rows out.</param>
    /// <param name="riskChanges">Third parties whose risk level changed.</param>
    /// <param name="attachmentNote">Sentence that tells what the attached file holds, or that it was left out.</param>
    /// <param name="timeZoneId">IANA zone of the schedule; the date is shown in UTC when absent or unknown.</param>
    /// <returns>Subject, text and HTML.</returns>
    public static (string Subject, string Text, string Html) Build(string clientName, string tenantCode, MonitoringRunCompletedData data, string portalBaseUrl, int? newMatches = null, int? riskChanges = null, string? attachmentNote = null, string? timeZoneId = null)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(tenantCode);
        ArgumentNullException.ThrowIfNull(portalBaseUrl);
        var portal = portalBaseUrl.TrimEnd('/');
        var client = Uri.EscapeDataString(tenantCode);
        var link = $"{portal}/monitoreo?corrida={data.RunId}&cliente={client}";
        string? ScreeningLink(Guid? id) => id is { } screening ? $"{portal}/busquedas/{screening}?cliente={client}" : null;

        var attention = data.SuppliersNewFindings + data.SuppliersChanged;
        const string title = "Resumen del monitoreo de terceros";
        var subject = attention > 0
            ? $"Radar: {attention} {Terceros(attention)} con novedades \u00B7 {clientName}"
            : $"Radar: resumen del monitoreo \u00B7 {clientName}";
        var plan = string.IsNullOrWhiteSpace(data.ScheduleName)
            ? null
            : $"{data.ScheduleName}{(string.IsNullOrWhiteSpace(data.Scope) ? string.Empty : $" ({data.Scope})")}";
        if (data.ScheduleName is { Length: > 0 } scheduleName)
        {
            subject += $" \u00B7 {scheduleName}";
        }

        var lead = attention > 0
            ? $"Se detectaron novedades en {attention} {Terceros(attention)}."
            : "La revisi\u00F3n termin\u00F3 sin novedades.";
        if (data.SuppliersFailed > 0)
        {
            lead += data.SuppliersFailed == 1 ? " 1 tercero no se pudo revisar." : $" {data.SuppliersFailed} terceros no se pudieron revisar.";
        }

        var when = $"{clientName} \u00B7 {FormatDate(data.CompletedAt, timeZoneId)}";
        var trigger = data.Trigger == MonitoringTrigger.Manual ? "Manual" : "Programada";
        var schedule = plan is null ? string.Empty : $" \u00B7 Programaci\u00F3n: {plan}";
        var origin = $"Origen: {trigger}{schedule}";
        var listed = data.Suppliers.Take(MaxNames).Select(supplier => (supplier.Name, Link: ScreeningLink(supplier.ScreeningId))).ToList();
        var more = attention - listed.Count;
        var reason = $"Recibe este correo porque su direcci\u00F3n figura entre los destinatarios del monitoreo de {clientName}.";

        var rows = new List<(string Label, int Value, Tone Tone)> { ("Terceros revisados", data.SuppliersTotal, Tone.Neutral) };
        if (newMatches is { } matches)
        {
            rows.Add(("Nuevas coincidencias", matches, matches > 0 ? Tone.Amber : Tone.Neutral));
            var risk = riskChanges ?? 0;
            rows.Add(("Cambios de nivel de riesgo", risk, risk > 0 ? Tone.Amber : Tone.Neutral));
        }

        rows.Add(("Con hallazgos nuevos", data.SuppliersNewFindings, data.SuppliersNewFindings > 0 ? Tone.Red : Tone.Neutral));
        rows.Add(("Con cambios en hallazgos", data.SuppliersChanged, data.SuppliersChanged > 0 ? Tone.Amber : Tone.Neutral));
        rows.Add(("Sin cambios", data.SuppliersUnchanged, Tone.Neutral));
        rows.Add(("Primera revisi\u00F3n", data.SuppliersBaseline, Tone.Neutral));
        rows.Add(("No se pudieron revisar", data.SuppliersFailed, data.SuppliersFailed > 0 ? Tone.Red : Tone.Neutral));

        const string action = "Ver la revisi\u00F3n en Radar";
        var text = new StringBuilder();
        text.AppendLine(title).AppendLine(lead).AppendLine();
        text.AppendLine(when).AppendLine(origin).AppendLine();
        foreach (var (label, value, _) in rows)
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"- {label}: {value}");
        }

        if (listed.Count > 0)
        {
            text.AppendLine().AppendLine("Terceros con novedades:");
            listed.ForEach(item => text.AppendLine(item.Link is null ? $"- {item.Name}" : $"- {item.Name}: {item.Link}"));
            if (more > 0)
            {
                text.AppendLine(CultureInfo.InvariantCulture, $"- y {more} m\u00E1s");
            }
        }

        if (attachmentNote is not null)
        {
            text.AppendLine().AppendLine(attachmentNote);
        }

        text.AppendLine().AppendLine(CultureInfo.InvariantCulture, $"{action}: {link}");
        text.AppendLine().AppendLine("--").AppendLine(reason).AppendLine(Footer);

        var body = new StringBuilder();
        body.Append(CultureInfo.InvariantCulture, $"<p style=\"margin:0 0 16px;font-size:15px;line-height:22px\">{Encode(lead)}</p>");
        body.Append(CultureInfo.InvariantCulture, $"<p style=\"margin:0 0 4px;color:{Muted};font-size:14px\">{Encode(when)}</p>");
        body.Append(CultureInfo.InvariantCulture, $"<p style=\"margin:0 0 16px;color:{Muted};font-size:14px\">{Encode(origin)}</p>");
        body.Append("<table role=\"presentation\" width=\"100%\" cellpadding=\"0\" cellspacing=\"0\" style=\"border-collapse:separate;border-spacing:8px\">");
        for (var i = 0; i < rows.Count; i += 2)
        {
            body.Append("<tr>");
            for (var j = i; j < i + 2; j++)
            {
                body.Append(j < rows.Count ? Cell(rows[j]) : "<td></td>");
            }

            body.Append("</tr>");
        }

        body.Append("</table>");
        if (listed.Count > 0)
        {
            body.Append("<p style=\"margin:16px 0 4px;font-weight:bold;font-size:14px\">Terceros con novedades</p><ul style=\"margin:0;padding-left:20px;font-size:14px;line-height:22px\">");
            listed.ForEach(item => body.Append(item.Link is null ? $"<li>{Encode(item.Name)}</li>" : $"<li>{Anchor(item.Link, item.Name)}</li>"));
            if (more > 0)
            {
                body.Append(CultureInfo.InvariantCulture, $"<li>y {more} m\u00E1s</li>");
            }

            body.Append("</ul>");
        }

        if (attachmentNote is not null)
        {
            body.Append(CultureInfo.InvariantCulture, $"<p style=\"margin:16px 0 0;font-size:14px\">{Encode(attachmentNote)}</p>");
        }

        body.Append(Button(link, action));
        body.Append(CultureInfo.InvariantCulture, $"<p style=\"margin:0 0 16px;color:{Muted};font-size:12px;word-break:break-all\">Si el bot\u00F3n no funciona, copie este enlace en su navegador: {Anchor(link, link)}</p>");
        return (subject, text.ToString(), Render(title, lead, body.ToString(), reason, Footer));
    }

    /// <summary>Builds the test email, with the same look as the monitoring one, and tells which portal the links of the emails open.</summary>
    /// <param name="portalBaseUrl">Absolute base URL of the portal, with its path prefix if any.</param>
    /// <returns>Subject, text and HTML.</returns>
    public static (string Subject, string Text, string Html) BuildTest(string portalBaseUrl)
    {
        ArgumentNullException.ThrowIfNull(portalBaseUrl);
        var home = $"{portalBaseUrl.TrimEnd('/')}/";
        const string title = "Correo de prueba";
        const string lead = "Este es un correo de prueba de Radar. Si lo recibi\u00F3, el env\u00EDo de correo est\u00E1 bien configurado.";
        const string portalLine = "Los enlaces de los avisos de monitoreo abren el portal en esta direcci\u00F3n:";
        const string action = "Abrir Radar";
        var text = new StringBuilder()
            .AppendLine(title).AppendLine(lead).AppendLine()
            .AppendLine(CultureInfo.InvariantCulture, $"{portalLine} {home}").AppendLine()
            .AppendLine(CultureInfo.InvariantCulture, $"{action}: {home}").AppendLine()
            .AppendLine("--").AppendLine(Footer)
            .ToString();
        var body = $"<p style=\"margin:0 0 8px;font-size:15px;line-height:22px\">{Encode(lead)}</p>"
            + $"<p style=\"margin:0;font-size:14px;line-height:22px\">{Encode(portalLine)} {Anchor(home, home)}</p>"
            + Button(home, action);
        return ("Radar: correo de prueba", text, Render(title, lead, body, null, Footer));
    }

    private static string Terceros(int count) => count == 1 ? "tercero" : "terceros";

    private static string FormatDate(DateTimeOffset instant, string? timeZoneId)
    {
        if (!string.IsNullOrWhiteSpace(timeZoneId) && !string.Equals(timeZoneId, "UTC", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                var zone = TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);
                var label = timeZoneId == "America/Lima" ? "hora de Lima" : timeZoneId;
                return $"{TimeZoneInfo.ConvertTime(instant, zone).ToString("dd/MM/yyyy HH:mm", Spanish)} ({label})";
            }
            catch (Exception exception) when (exception is TimeZoneNotFoundException or InvalidTimeZoneException)
            {
                // Falls through to UTC.
            }
        }

        return $"{instant.UtcDateTime.ToString("dd/MM/yyyy HH:mm", Spanish)} (UTC)";
    }

    private static string Cell((string Label, int Value, Tone Tone) row)
    {
        var (background, border, color) = row.Tone switch
        {
            Tone.Amber => ("#fff7e0", "#f5c542", "#8a5a00"),
            Tone.Red => ("#fdeceb", "#e5a19b", "#b42318"),
            _ => (Page, Line, Ink),
        };
        return $"<td width=\"50%\" valign=\"top\" style=\"background:{background};border:1px solid {border};border-radius:4px;padding:12px 14px\">"
            + $"<div style=\"font-size:24px;line-height:28px;font-weight:bold;color:{color}\">{row.Value.ToString(CultureInfo.InvariantCulture)}</div>"
            + $"<div style=\"font-size:13px;color:{Muted};padding-top:2px\">{Encode(row.Label)}</div></td>";
    }
}
