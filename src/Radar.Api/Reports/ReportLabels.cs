using System.Globalization;
using Radar.Api.Domain.Screening;
using Radar.Contracts;

namespace Radar.Api.Reports;

/// <summary>Spanish texts of the PDF report.</summary>
public static class ReportLabels
{
    public static string Risk(RiskLevel level) => level switch
    {
        RiskLevel.High => "Alto",
        RiskLevel.Medium => "Medio",
        RiskLevel.Low => "Bajo",
        _ => "Sin riesgo",
    };

    public static string Severity(string? severity) => Severities.Normalize(severity) switch
    {
        Severities.High => "Alto",
        Severities.Medium => "Medio",
        Severities.Low => "Bajo",
        _ => "—",
    };

    public static string Subject(SubjectType type) => type == SubjectType.Company ? "Persona jurídica" : "Persona natural";

    public static string Origin(ScreeningOrigin origin) => origin == ScreeningOrigin.Automatic ? "Automática (monitoreo periódico)" : "Manual";

    public static string Search(SearchStatus status) => status switch
    {
        SearchStatus.Completed => "Completada",
        SearchStatus.Failed => "Con error",
        SearchStatus.Expired => "Expirada",
        SearchStatus.Skipped => "No aplica",
        _ => "En curso",
    };

    public static string Moment(DateTimeOffset? value) =>
        value is null ? "—" : value.Value.UtcDateTime.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture) + " UTC";

    public static string Dash(string? value) => string.IsNullOrWhiteSpace(value) ? "—" : value.Trim();

    /// <summary>Title of the block that explains how the risk level is calculated.</summary>
    public const string RiskRuleTitle = "¿Cómo se calcula el nivel de riesgo?";

    /// <summary>One block of the risk-level explanation: a heading and its bullet points.</summary>
    public sealed record RiskRuleSection(string Heading, IReadOnlyList<string> Items);

    /// <summary>The rule behind the risk level (highest severity) and the severity of each source; mirrors <c>web/src/app/entities/risk-rule.ts</c> (a unit test keeps them equal).</summary>
    public static readonly IReadOnlyList<RiskRuleSection> RiskRule =
    [
        new("Regla general",
        [
            "El nivel de riesgo de la búsqueda es el de su hallazgo más grave entre todas las fuentes consultadas.",
            "Los hallazgos no se suman ni se promedian.",
        ]),
        new("Niveles de riesgo",
        [
            "Alto: hay al menos un hallazgo de severidad alta.",
            "Medio: no hay hallazgos altos, pero sí al menos uno de severidad media.",
            "Bajo: solo hay hallazgos de severidad baja.",
            "Sin riesgo: no se encontraron hallazgos.",
        ]),
        new("Cómo se define la severidad de cada hallazgo",
        [
            "Listas y registros internacionales: cada coincidencia de nombre o documento es un hallazgo. Si coincide el documento o el nombre es prácticamente idéntico, la severidad es alta; si la coincidencia es parcial, se considera un posible homónimo y la severidad es baja.",
            "Registros de Perú (SUNAT, OSCE, SEACE, INDECOPI): la severidad depende de la condición del registro; por ejemplo, un RUC «no habido» o dado de baja es de severidad alta.",
            "Medios adversos: solo se consideran las noticias que se refieren al tercero y le atribuyen hechos adversos. La severidad es la de la categoría de riesgo más alta de la nota. Si el tercero es víctima o solo se le menciona, no se genera hallazgo.",
        ]),
        new("Aspectos a considerar",
        [
            "Las fuentes sin resultado (con error, expiradas, canceladas o que no aplican al tercero) no aportan hallazgos y no modifican el nivel.",
            "Si alguna fuente no respondió, el resultado es parcial: el nivel podría estar subestimado, y “Sin riesgo” solo significa que no se encontró resultado en las fuentes disponibles.",
        ]),
    ];
}
