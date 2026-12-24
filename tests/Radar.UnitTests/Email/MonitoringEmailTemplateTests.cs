using System.Globalization;
using System.Net;
using Radar.Api.Domain.Monitoring;
using Radar.Api.Domain.Screening;
using Radar.Api.Email;
using Radar.Api.Monitoring;

namespace Radar.UnitTests.Email;

/// <summary>Covers the content of the monitoring email.</summary>
public sealed class MonitoringEmailTemplateTests
{
    private const string Portal = "https://portal.example.test/radar/";
    private static readonly Guid RunId = Guid.Parse("0199a1b2-0000-7000-8000-000000000001");
    private static readonly Guid ScreeningId = Guid.Parse("0199a1b2-0000-7000-8000-0000000000aa");

    private static MonitoringRunCompletedData Data(int newFindings, params string[] names) => Data(newFindings, MonitoringTrigger.Scheduled, [.. names.Select(name => Summary(name, null))]);

    private static MonitoringRunCompletedData Data(int newFindings, MonitoringTrigger trigger, IReadOnlyList<SupplierChangeSummary> suppliers, string? scheduleName = null) => new(
        RunId,
        trigger,
        DateTimeOffset.Parse("2026-12-01T10:00:00Z", CultureInfo.InvariantCulture),
        DateTimeOffset.Parse("2026-12-01T10:05:00Z", CultureInfo.InvariantCulture),
        10,
        newFindings,
        0,
        10 - newFindings,
        0,
        0,
        suppliers,
        scheduleName is null ? null : Guid.NewGuid(),
        scheduleName,
        scheduleName is null ? null : "Nivel de riesgo: Alto");

    private static SupplierChangeSummary Summary(string name, Guid? screeningId) => new(Guid.NewGuid(), name, SupplierChangeKind.NewFindings, null, RiskLevel.High, 1, 0, 0, screeningId);

    [Fact]
    public void it_lists_names_and_opens_the_run_of_the_client_in_both_bodies()
    {
        var (subject, text, html) = MonitoringEmailTemplate.Build("Acme", "acme", Data(2, "Tercero Uno", "Tercero Dos"), Portal);

        var link = $"https://portal.example.test/radar/monitoreo?corrida={RunId}&cliente=acme";
        Assert.Contains("2 terceros con novedades", subject, StringComparison.Ordinal);
        Assert.Contains("Tercero Uno", text, StringComparison.Ordinal);
        Assert.Contains("Tercero Uno", html, StringComparison.Ordinal);
        Assert.Contains(link, text, StringComparison.Ordinal);
        Assert.Contains($"href=\"{WebUtility.HtmlEncode(link)}\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain("/monitoring/runs", html, StringComparison.Ordinal);
    }

    [Fact]
    public void the_client_code_is_escaped_in_the_links()
    {
        var (_, text, _) = MonitoringEmailTemplate.Build("Acme", "a b&c", Data(0), "https://portal.example.test");

        Assert.Contains($"https://portal.example.test/monitoreo?corrida={RunId}&cliente=a%20b%26c", text, StringComparison.Ordinal);
    }

    [Fact]
    public void each_tercero_with_a_screening_links_to_it_and_the_others_are_plain_text()
    {
        var data = Data(2, MonitoringTrigger.Scheduled, [Summary("Con Busqueda SAC", ScreeningId), Summary("Sin Busqueda SAC", null)]);

        var (_, text, html) = MonitoringEmailTemplate.Build("Acme", "acme", data, Portal);

        var screening = $"https://portal.example.test/radar/busquedas/{ScreeningId}?cliente=acme";
        Assert.Contains($"<a href=\"{WebUtility.HtmlEncode(screening)}\"", html, StringComparison.Ordinal);
        Assert.Contains("Con Busqueda SAC</a>", html, StringComparison.Ordinal);
        Assert.Contains("<li>Sin Busqueda SAC</li>", html, StringComparison.Ordinal);
        Assert.Contains($"- Con Busqueda SAC: {screening}", text, StringComparison.Ordinal);
        Assert.Contains("- Sin Busqueda SAC" + Environment.NewLine, text, StringComparison.Ordinal);
    }

    [Fact]
    public void it_speaks_of_terceros_like_the_portal_and_names_the_brand()
    {
        var (subject, text, html) = MonitoringEmailTemplate.Build("Acme", "acme", Data(1, "Tercero Uno"), Portal);

        foreach (var body in new[] { subject, text, html })
        {
            Assert.DoesNotContain("proveedor", body, StringComparison.OrdinalIgnoreCase);
        }

        Assert.Contains("Resumen del monitoreo de terceros", text, StringComparison.Ordinal);
        Assert.Contains("Ver la revisi\u00F3n en Radar", text, StringComparison.Ordinal);
        Assert.Contains("EY Forensic", html, StringComparison.Ordinal);
    }

    [Fact]
    public void it_tells_the_origin_and_the_schedule_of_the_run()
    {
        var (_, scheduledText, _) = MonitoringEmailTemplate.Build("Acme", "acme", Data(0, MonitoringTrigger.Scheduled, [], "Cr\u00EDticos"), Portal);
        var (_, manualText, _) = MonitoringEmailTemplate.Build("Acme", "acme", Data(0, MonitoringTrigger.Manual, []), Portal);

        Assert.Contains("Origen: Programada \u00B7 Programaci\u00F3n: Cr\u00EDticos (Nivel de riesgo: Alto)", scheduledText, StringComparison.Ordinal);
        Assert.Contains("Origen: Manual", manualText, StringComparison.Ordinal);
    }

    [Fact]
    public void the_html_starts_with_a_hidden_preheader_that_the_text_also_says()
    {
        var (_, text, html) = MonitoringEmailTemplate.Build("Acme", "acme", Data(2, "Tercero Uno", "Tercero Dos"), Portal);

        const string lead = "Se detectaron novedades en 2 terceros.";
        Assert.Contains("<div style=\"display:none;", html, StringComparison.Ordinal);
        Assert.True(html.IndexOf(lead, StringComparison.Ordinal) < html.IndexOf("<h1", StringComparison.Ordinal));
        Assert.Contains(lead, text, StringComparison.Ordinal);
    }

    [Fact]
    public void it_escapes_html_in_names_and_links()
    {
        var data = Data(1, MonitoringTrigger.Scheduled, [Summary("<script>x</script>", ScreeningId)]);

        var (_, _, html) = MonitoringEmailTemplate.Build("A&B <Corp>", "acme", data, Portal);

        Assert.DoesNotContain("<script>", html, StringComparison.Ordinal);
        Assert.DoesNotContain("<Corp>", html, StringComparison.Ordinal);
        Assert.Contains("&lt;script&gt;x&lt;/script&gt;", html, StringComparison.Ordinal);
        Assert.Contains("&amp;cliente=acme", html, StringComparison.Ordinal);
    }

    [Fact]
    public void the_html_has_the_metrics_the_button_and_no_tracking_and_shows_the_hour_of_lima()
    {
        var (_, text, html) = MonitoringEmailTemplate.Build("Acme", "acme", Data(2, "Tercero Uno"), Portal, 5, 1, null, "America/Lima");

        foreach (var label in new[] { "Terceros revisados", "Nuevas coincidencias", "Cambios de nivel de riesgo", "Con hallazgos nuevos", "Con cambios en hallazgos", "Sin cambios", "Primera revisi\u00F3n", "No se pudieron revisar" })
        {
            Assert.Contains(WebUtility.HtmlEncode(label), html, StringComparison.Ordinal);
            Assert.Contains(label, text, StringComparison.Ordinal);
        }

        Assert.Contains(WebUtility.HtmlEncode("Ver la revisi\u00F3n en Radar"), html, StringComparison.Ordinal);
        Assert.Contains("01/12/2026 05:05 (hora de Lima)", html, StringComparison.Ordinal);
        Assert.Contains("#ffe600", html, StringComparison.Ordinal);
        Assert.DoesNotContain("<script", html, StringComparison.Ordinal);
        Assert.DoesNotContain("<img", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("sendgrid", html, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void without_a_zone_the_date_says_it_is_utc()
    {
        var (_, text, _) = MonitoringEmailTemplate.Build("Acme", "acme", Data(0), Portal);

        Assert.Contains("01/12/2026 10:05 (UTC)", text, StringComparison.Ordinal);
    }

    [Fact]
    public void sendgrid_does_not_rewrite_the_links()
    {
        var message = new EmailMessage(Guid.NewGuid(), "a@b.test", "s", "t", "<a href=\"https://radar.test\">x</a>");

        var payload = SendGridEmailSender.Payload(message, new EmailOptions());

        Assert.Contains("\"click_tracking\":{\"enable\":false,\"enable_text\":false}", payload, StringComparison.Ordinal);
        Assert.Contains("\"open_tracking\":{\"enable\":false}", payload, StringComparison.Ordinal);
    }

    [Fact]
    public void without_news_the_subject_is_a_plain_summary()
    {
        var (subject, text, _) = MonitoringEmailTemplate.Build("Acme", "acme", Data(0), Portal);

        Assert.Contains("resumen del monitoreo", subject, StringComparison.Ordinal);
        Assert.Contains("La revisi\u00F3n termin\u00F3 sin novedades.", text, StringComparison.Ordinal);
    }

    [Fact]
    public void the_test_email_says_which_portal_its_links_open()
    {
        var (subject, text, html) = MonitoringEmailTemplate.BuildTest("https://portal.example.test/radar/");

        Assert.Equal("Radar: correo de prueba", subject);
        Assert.Contains("https://portal.example.test/radar/", text, StringComparison.Ordinal);
        Assert.Contains("href=\"https://portal.example.test/radar/\"", html, StringComparison.Ordinal);
        Assert.Contains("Abrir Radar", html, StringComparison.Ordinal);
        Assert.DoesNotContain("EY Radar", html, StringComparison.Ordinal);
    }
}
