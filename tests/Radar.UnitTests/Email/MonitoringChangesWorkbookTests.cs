using System.Text;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using Radar.Api.Domain.Monitoring;
using Radar.Api.Domain.Screening;
using Radar.Api.Email;
using Radar.Api.Infrastructure.Persistence;

namespace Radar.UnitTests.Email;

/// <summary>Covers the Excel of changes and how the providers carry the attachment.</summary>
public sealed class MonitoringChangesWorkbookTests
{
    private static SupplierChange Change(string name, string? details) => new()
    {
        Id = Guid.NewGuid(),
        SupplierId = Guid.NewGuid(),
        SupplierName = name,
        ChangeKind = SupplierChangeKind.NewFindings,
        PreviousRiskLevel = RiskLevel.None,
        RiskLevel = RiskLevel.High,
        NewCount = 2,
        Details = details,
    };

    private static List<string[]> Read(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes);
        using var document = SpreadsheetDocument.Open(stream, false);
        var sheet = document.WorkbookPart!.WorksheetParts.Single().Worksheet!;
        return [.. sheet.Descendants<Row>().Select(row => row.Descendants<Cell>().Select(cell => cell.InnerText).ToArray())];
    }

    [Fact]
    public void it_writes_one_row_per_finding_with_the_document_and_the_risk_levels()
    {
        var change = Change("Alfa SAC", """[{"change":"New","source":"OFAC","type":"Sanction","name":"Alfa","severity":"High"}]""");
        var documents = new Dictionary<Guid, (string?, string?)> { [change.SupplierId] = ("RUC", "20100070970") };

        var (content, rows) = MonitoringChangesWorkbook.Build([change], documents, 100);

        Assert.Equal(1, rows);
        var sheet = Read(content);
        Assert.Equal(MonitoringChangesWorkbook.Headers.Count, sheet[0].Length);
        Assert.Contains("Alfa SAC", sheet[1]);
        Assert.Contains("20100070970", sheet[1]);
        Assert.Contains("OFAC", sheet[1]);
        Assert.Contains("Alto", sheet[1]);
    }

    [Fact]
    public void it_keeps_a_row_for_a_change_without_details_and_honours_the_row_cap()
    {
        var details = """[{"change":"New","source":"A","type":"t"},{"change":"New","source":"B","type":"t"}]""";

        var (_, capped) = MonitoringChangesWorkbook.Build([Change("Uno", details), Change("Dos", null)], new Dictionary<Guid, (string?, string?)>(), 2);
        var (_, all) = MonitoringChangesWorkbook.Build([Change("Uno", null)], new Dictionary<Guid, (string?, string?)>(), 10);

        Assert.Equal(2, capped);
        Assert.Equal(1, all);
    }

    [Fact]
    public void the_file_provider_builds_a_multipart_mixed_message_with_the_attachment()
    {
        var message = new EmailMessage(Guid.NewGuid(), "a@b.test", "Asunto", "texto", "<p>html</p>", new EmailAttachment("cambios.xlsx", "application/octet-stream", Encoding.UTF8.GetBytes("datos")));

        var eml = FileEmailSender.Build(message, new EmailOptions());

        Assert.Contains("multipart/mixed", eml, StringComparison.Ordinal);
        Assert.Contains("filename=\"cambios.xlsx\"", eml, StringComparison.Ordinal);
        Assert.Contains(Convert.ToBase64String(Encoding.UTF8.GetBytes("datos")), eml, StringComparison.Ordinal);
    }

    [Fact]
    public void the_sendgrid_payload_carries_the_attachment_in_base64_only_when_there_is_one()
    {
        var plain = new EmailMessage(Guid.NewGuid(), "a@b.test", "s", "t", "h");
        var withFile = plain with { Attachment = new EmailAttachment("c.xlsx", "application/octet-stream", [1, 2, 3]) };

        Assert.DoesNotContain("attachments", SendGridEmailSender.Payload(plain, new EmailOptions()), StringComparison.Ordinal);
        var payload = SendGridEmailSender.Payload(withFile, new EmailOptions());
        Assert.Contains("\"filename\":\"c.xlsx\"", payload, StringComparison.Ordinal);
        Assert.Contains(Convert.ToBase64String([1, 2, 3]), payload, StringComparison.Ordinal);
    }
}
