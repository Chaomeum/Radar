using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Tables;
using MigraDoc.Rendering;
using Radar.Api.Domain.Screening;
using Radar.Api.Screening;
using Radar.Contracts;

namespace Radar.Api.Reports;

/// <summary>Draws the PDF of a screening: an executive first page and the detail of every source after it. Sober corporate look with the EY yellow as the only accent.</summary>
public static class ScreeningReportRenderer
{
    private static readonly Color Yellow = new(255, 230, 0);
    private static readonly Color Ink = new(46, 46, 56);
    private static readonly Color Grey = new(116, 116, 128);
    private static readonly Color Line = new(207, 207, 213);
    private static readonly Color Band = new(242, 242, 244);

    /// <summary>Returns the PDF bytes of <paramref name="model"/>.</summary>
    public static byte[] Render(ScreeningReportModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        ReportFontResolver.Install();
        var document = new Document();
        document.Info.Title = $"Reporte de búsqueda — {model.SubjectName}";
        document.Info.Author = "EY Integrity · Radar";
        Styles(document);
        var section = document.AddSection();
        Page(section);
        Footer(section, model);
        Executive(section, model);
        Detail(section, model);

        var renderer = new PdfDocumentRenderer { Document = document };
        renderer.RenderDocument();
        using var stream = new MemoryStream();
        renderer.PdfDocument.Save(stream, false);
        return stream.ToArray();
    }

    private static void Styles(Document document)
    {
        var normal = document.Styles[StyleNames.Normal]!;
        normal.Font.Name = ReportFontResolver.Family;
        normal.Font.Size = 9;
        normal.Font.Color = Ink;
        normal.ParagraphFormat.SpaceAfter = 2;
    }

    private static void Page(Section section)
    {
        var setup = section.PageSetup;
        setup.PageFormat = PageFormat.A4;
        setup.LeftMargin = Unit.FromCentimeter(1.8);
        setup.RightMargin = Unit.FromCentimeter(1.8);
        setup.TopMargin = Unit.FromCentimeter(1.8);
        setup.BottomMargin = Unit.FromCentimeter(2.2);
        setup.FooterDistance = Unit.FromCentimeter(0.9);
    }

    private static void Footer(Section section, ScreeningReportModel model)
    {
        var footer = section.Footers.Primary;
        var note = footer.AddParagraph($"Confidencial. Información de uso exclusivo del cliente; su reproducción o difusión sin autorización está prohibida. Generado el {ReportLabels.Moment(model.GeneratedAt)}.");
        note.Format.Font.Size = 7;
        note.Format.Font.Color = Grey;
        note.Format.Borders.Top = new Border { Width = 0.5, Color = Line };
        note.Format.SpaceBefore = 4;
        var pages = footer.AddParagraph("Página ");
        pages.Format.Font.Size = 7;
        pages.Format.Font.Color = Grey;
        pages.Format.Alignment = ParagraphAlignment.Right;
        pages.AddPageField();
        pages.AddText(" de ");
        pages.AddNumPagesField();
    }

    private static void Executive(Section section, ScreeningReportModel model)
    {
        var brand = section.AddParagraph("EY Integrity · Radar");
        brand.Format.Font.Size = 8;
        brand.Format.Font.Color = Grey;
        var title = section.AddParagraph("Reporte de búsqueda");
        title.Format.Font.Size = 20;
        title.Format.Font.Bold = true;
        title.Format.Borders.Bottom = new Border { Width = 3, Color = Yellow };
        title.Format.SpaceAfter = 10;

        Heading(section, "Datos de la búsqueda");
        var data = NewTable(section, 4.6, 12.8);
        Pair(data, "Tercero", model.SubjectName);
        Pair(data, "Tipo de persona", ReportLabels.Subject(model.SubjectType));
        Pair(data, "Tipo de documento", ReportLabels.Dash(model.DocumentType));
        Pair(data, "Número de documento", ReportLabels.Dash(model.DocumentNumber));
        Pair(data, "País", ReportLabels.Dash(model.Country));
        Pair(data, "Usuario", ReportLabels.Dash(model.RequestedBy));
        Pair(data, "Fecha y hora de la búsqueda", ReportLabels.Moment(model.RequestedAt));
        Pair(data, "Fecha y hora de término", ReportLabels.Moment(model.CompletedAt));
        Pair(data, "Tipo de búsqueda", ReportLabels.Origin(model.Origin));
        Pair(data, "Alcance", model.Scope switch
        {
            SearchScope.Recommended => "Recomendada",
            SearchScope.Exhaustive => "Exhaustiva",
            SearchScope.Custom => "Personalizada",
            _ => "Sin registro",
        });
        var counts = model.Coverage;
        Pair(data, "Cobertura", counts.Selected is not null && counts.Excluded is not null
            ? $"Elegidas {counts.Selected} · Excluidas {counts.Excluded} · Planificadas {counts.Planned}"
            : $"Planificadas {counts.Planned} · Selección original sin registro");
        Pair(data, "Completadas", $"Sin caché {counts.Fresh} · Desde caché {counts.Cached}");
        Pair(data, "Otros estados", $"Omitidas {counts.Skipped} · Con error {counts.Failed} · Expiradas {counts.Expired} · Canceladas {counts.Cancelled} · En curso {counts.InProgress}");
        if (counts.Reconciled == false)
        {
            Pair(data, "Revisar cobertura", "El total elegido difiere de la suma de fuentes planificadas y excluidas.");
        }

        Heading(section, "Resultado");
        var result = NewTable(section, 4.6, 12.8);
        Pair(result, "Nivel de riesgo", model.RiskLevel == Domain.Screening.RiskLevel.None
            ? (model.RequiresReview ? "No concluyente" : "Sin hallazgos") : ReportLabels.Risk(model.RiskLevel), bold: true);
        Pair(result, "Coincidencias observadas", model.TotalMatches.ToString(System.Globalization.CultureInfo.InvariantCulture));
        if (model.RequiresReview)
        {
            Pair(result, "Observación", "Evaluación pendiente de revisión. El nivel refleja únicamente los hallazgos disponibles. Consulta el detalle por fuente.");
        }

        Heading(section, "Coincidencias por fuente");
        var sources = NewGrid(section, [7.0, 3.6, 3.4, 3.4], ["Fuente", "Categoría", "Estado", "Coincidencias"]);
        foreach (var source in model.Sources)
        {
            Row(sources, source.Name, source.Category, SourceStatus(source), Matches(source));
        }

        if (model.Exclusions.Count > 0)
        {
            Heading(section, "Fuentes excluidas");
            var excluded = NewGrid(section, [5.0, 12.4], ["Código", "Motivo"]);
            foreach (var item in model.Exclusions)
            {
                Row(excluded, item.Source, item.Reason switch
                {
                    NotApplicableReasons.SubjectTypeNotSupported => "Tipo de persona incompatible",
                    NotApplicableReasons.CountryMismatch => "Restricción de país",
                    _ => "Motivo pendiente de revisión",
                });
            }
        }

        Heading(section, "Hallazgos relevantes");
        if (model.RelevantFindings.Count == 0)
        {
            Note(section, "No hay hallazgos de severidad media o alta en los resultados disponibles.");
        }
        else
        {
            var findings = NewGrid(section, [2.0, 3.6, 11.8], ["Severidad", "Fuente", "Hallazgo"]);
            foreach (var finding in model.RelevantFindings)
            {
                Row(findings, ReportLabels.Severity(finding.Severity), finding.SourceName, Describe(finding));
            }
        }

        if (model.IncompatibleComparison)
        {
            Note(section, "No se pudo verificar una consulta nueva con el mismo alcance y reglas. No se infieren cierres de hallazgos anteriores.");
        }

        if (model.Comparison is { } comparison)
        {
            Heading(section, "Cambios frente a la búsqueda anterior");
            var changes = NewTable(section, 4.6, 12.8);
            Pair(changes, "Búsqueda anterior", ReportLabels.Moment(comparison.PreviousRequestedAt));
            Pair(changes, "Nivel de riesgo", $"{ReportLabels.Risk(comparison.PreviousRiskLevel)} → {ReportLabels.Risk(comparison.RiskLevel)}");
            Pair(changes, "Coincidencias", $"{comparison.PreviousMatches} → {comparison.Matches}");
            Pair(changes, "Hallazgos nuevos", comparison.NewFindings.Count.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Pair(changes, "Hallazgos que ya no aparecen", comparison.ResolvedFindings.ToString(System.Globalization.CultureInfo.InvariantCulture));
            if (comparison.NewFindings.Count > 0)
            {
                var added = NewGrid(section, [2.0, 3.6, 11.8], ["Severidad", "Fuente", "Hallazgo nuevo"]);
                foreach (var finding in comparison.NewFindings.Take(15))
                {
                    Row(added, ReportLabels.Severity(finding.Severity), finding.SourceName, Describe(finding));
                }
            }
        }

        Heading(section, ReportLabels.RiskRuleTitle);
        foreach (var block in ReportLabels.RiskRule)
        {
            Note(section, block.Heading);
            foreach (var item in block.Items)
            {
                Note(section, "• " + item);
            }
        }
    }

    private static void Detail(Section section, ScreeningReportModel model)
    {
        section.AddPageBreak();
        var title = section.AddParagraph("Detalle por fuente");
        title.Format.Font.Size = 16;
        title.Format.Font.Bold = true;
        title.Format.Borders.Bottom = new Border { Width = 3, Color = Yellow };
        title.Format.SpaceAfter = 8;

        foreach (var source in model.Sources)
        {
            Heading(section, $"{source.Name} · {SourceStatus(source)} · Coincidencias {Matches(source)}");
            if (source.RetrievedAt is { } retrievedAt)
            {
                Note(section, $"Fecha de obtención · {ReportLabels.Moment(retrievedAt)}");
            }
            if (source.Status == SearchStatus.Completed && source.ReviewNote is { } note)
            {
                Note(section, note);
            }

            if (source.Findings.Count > 0)
            {
                var table = NewGrid(section, [2.0, 3.2, 8.2, 4.0], ["Severidad", "Tipo", "Descripción", "Coincidencia"]);
                foreach (var finding in source.Findings)
                {
                    var match = string.Join(" · ", new[] { finding.MatchedName, finding.MatchedDocument, finding.EventDate?.ToString("dd/MM/yyyy", System.Globalization.CultureInfo.InvariantCulture) }.Where(part => !string.IsNullOrWhiteSpace(part)));
                    Row(table, ReportLabels.Severity(finding.Severity), finding.FindingType, Describe(finding), ReportLabels.Dash(match));
                }
            }
            else if (source.Status != SearchStatus.Completed)
            {
                Note(section, ReportLabels.SearchIssue(source.ErrorCode));
            }
            else if (source.ReviewNote is null)
            {
                Note(section, "Sin hallazgos.");
            }
        }
    }

    private static string Matches(ReportSourceSection source) =>
        source.RetrievedAt is null || source.Status != SearchStatus.Completed || (source.MatchCount == 0 && source.ReviewNote is not null)
            ? "—" : source.MatchCount.ToString(System.Globalization.CultureInfo.InvariantCulture);

    private static string SourceStatus(ReportSourceSection source)
    {
        if (source.Status != SearchStatus.Completed)
        {
            return source.ErrorCode == SearchErrorCodes.Cancelled ? "Cancelada" : ReportLabels.Search(source.Status);
        }

        var label = source.ReviewNote is null ? "Completada" : "Revisar";
        return source.FromCache ? $"{label} · caché" : label;
    }

    private static string Describe(ReportFinding finding)
    {
        var text = Clean(finding.Description);
        if (finding.IdentityNote is { } note)
        {
            text = $"{note}\n{text}";
        }

        return string.IsNullOrWhiteSpace(finding.Url) ? text : $"{text}\n{Truncate(finding.Url, 110)}";
    }

    private static string Clean(string text) =>
        Truncate(new string([.. text.Where(c => !char.IsControl(c) || c == '\n')]), 600);

    private static string Truncate(string text, int max) => text.Length <= max ? text : text[..max] + "…";

    private static void Heading(Section section, string text)
    {
        var paragraph = section.AddParagraph(text);
        paragraph.Format.Font.Size = 11;
        paragraph.Format.Font.Bold = true;
        paragraph.Format.SpaceBefore = 12;
        paragraph.Format.SpaceAfter = 4;
        paragraph.Format.KeepWithNext = true;
    }

    private static void Note(Section section, string text)
    {
        var paragraph = section.AddParagraph(text);
        paragraph.Format.Font.Color = Grey;
        paragraph.Format.Font.Italic = true;
    }

    private static Table NewTable(Section section, double first, double second)
    {
        var table = section.AddTable();
        table.Borders.Bottom = new Border { Width = 0.5, Color = Line };
        table.AddColumn(Unit.FromCentimeter(first));
        table.AddColumn(Unit.FromCentimeter(second));
        return table;
    }

    private static void Pair(Table table, string label, string value, bool bold = false)
    {
        var row = table.AddRow();
        row.TopPadding = 2;
        row.BottomPadding = 2;
        row.Cells[0].AddParagraph(label).Format.Font.Color = Grey;
        var text = row.Cells[1].AddParagraph(value);
        text.Format.Font.Bold = bold;
    }

    private static Table NewGrid(Section section, double[] widths, string[] headers)
    {
        var table = section.AddTable();
        table.Borders.Bottom = new Border { Width = 0.5, Color = Line };
        foreach (var width in widths)
        {
            table.AddColumn(Unit.FromCentimeter(width));
        }

        var head = table.AddRow();
        head.HeadingFormat = true;
        head.Shading.Color = Band;
        head.TopPadding = 3;
        head.BottomPadding = 3;
        for (var index = 0; index < headers.Length; index++)
        {
            var paragraph = head.Cells[index].AddParagraph(headers[index]);
            paragraph.Format.Font.Bold = true;
            paragraph.Format.Font.Size = 8;
        }

        return table;
    }

    private static void Row(Table table, params string[] values)
    {
        var row = table.AddRow();
        row.TopPadding = 2;
        row.BottomPadding = 2;
        row.VerticalAlignment = VerticalAlignment.Top;
        for (var index = 0; index < values.Length; index++)
        {
            var paragraph = row.Cells[index].AddParagraph(values[index]);
            paragraph.Format.Font.Size = 8;
        }
    }
}
