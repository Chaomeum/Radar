using System.Globalization;
using Radar.Api.Domain.Screening;
using Radar.Contracts;

namespace Radar.Api.Reports;

/// <summary>Spanish texts of the PDF report.</summary>
public static class ReportLabels
{
    public static string? IdentityNote(string source, string? evidence) => evidence switch
    {
        IdentityEvidence.DocumentMatch => "Documento coincidente en la fuente.",
        IdentityEvidence.NameOnly when source == "WBDEBARRED" => "Solo nombre. El Banco Mundial no verificó el RUC.",
        IdentityEvidence.NameOnly when source == "FINRA" => "Solo nombre. Verifica el número CRD en BrokerCheck.",
        IdentityEvidence.NameOnly => "Solo nombre. Verifica la identidad en la ficha de OFAC.",
        IdentityEvidence.Insufficient => "Faltan datos para verificar la identidad.",
        _ => null,
    };

    public static string? ReviewNote(string? reviewCode) => reviewCode switch
    {
        "VerifyIdentity" => "Identidad pendiente de verificación. Contrasta el registro con otro identificador antes de atribuir el hallazgo.",
        "VerifySubjectType" => "Verifica el tipo de sujeto. El nombre figura en otra categoría de OFAC. La identidad no está confirmada.",
        "PartialResult" => "La fuente respondió parcialmente.",
        "VerifyNewsContext" => "Revisa el rol del tercero y el estado del caso en la evidencia de noticias.",
        "ProcessingLimit" => "Se alcanzó un límite de procesamiento de noticias.",
        "UnknownNewsWindow" => "Falta el período de una de las búsquedas de noticias. No se pueden comparar los resultados.",
        "ChangedNewsWindow" => "Cambió el período de búsqueda de noticias. Los resultados no son comparables.",
        "MissingNews" => "Algunas noticias anteriores no aparecen en esta búsqueda. Su ausencia no acredita que el caso se haya resuelto.",
        "MissingSeverity" => "Hay coincidencias sin severidad determinada.",
        null => null,
        _ => "Consulta sin resultado completo.",
    };

    public static string Risk(RiskLevel level) => level switch
    {
        RiskLevel.High => "Alto",
        RiskLevel.Medium => "Medio",
        RiskLevel.Low => "Bajo",
        _ => "Sin severidad asignada",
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

    public static string SearchIssue(string? code) => code switch
    {
        SearchErrorCodes.MissingTaxId => "Falta el documento requerido por la fuente.",
        SearchErrorCodes.InvalidTaxId => "El documento no es válido para esta fuente.",
        SearchErrorCodes.MissingCountry => "Falta el país del tercero.",
        SearchErrorCodes.Cancelled => "La consulta fue cancelada.",
        SearchErrorCodes.Expired or SearchErrorCodes.Timeout => "Se agotó el tiempo de consulta.",
        SearchErrorCodes.SourceUnavailable => "No se pudo conectar con la fuente.",
        SearchErrorCodes.ParseError => "No se pudo interpretar la respuesta.",
        SearchErrorCodes.RateLimited => "La fuente limitó las solicitudes.",
        SearchErrorCodes.AntiBotChallenge => "La fuente bloqueó la consulta automatizada.",
        SearchErrorCodes.CaptchaRequired => "La fuente requiere resolver un captcha.",
        SearchErrorCodes.ConsultantIdentityRequired => "La fuente requiere identificar al consultante.",
        SearchErrorCodes.UnsupportedSource => "El servicio no admite esta fuente.",
        SearchErrorCodes.WorkerError => "Ocurrió un error al ejecutar la consulta.",
        _ => "Consulta sin resultado disponible.",
    };

    public static string Search(SearchStatus status) => status switch
    {
        SearchStatus.Completed => "Completada",
        SearchStatus.Failed => "Con error",
        SearchStatus.Expired => "Expirada",
        SearchStatus.Skipped => "Omitida",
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
            "Sin severidad asignada indica que ningún hallazgo disponible tiene nivel de riesgo. Verifica la cobertura antes de concluir.",
        ]),
        new("Cómo se define la severidad de cada hallazgo",
        [
            "La severidad depende de la lista y del grado de coincidencia. OFAC compara personas con individuos y empresas con entidades. Verifica la identidad antes de atribuir una sanción.",
            "Registros de Perú (SUNAT, OSCE, SEACE, INDECOPI): la severidad depende de la condición del registro; por ejemplo, un RUC «no habido» o dado de baja es de severidad alta.",
            "Medios adversos: solo se consideran las noticias que se refieren al tercero y le atribuyen hechos adversos. La severidad es la de la categoría de riesgo más alta de la nota. Si el tercero es víctima o solo se le menciona, no se genera hallazgo.",
        ]),
        new("Aspectos a considerar",
        [
            "Las fuentes sin resultado (con error, expiradas, canceladas o que no aplican al tercero) no aportan hallazgos y no modifican el nivel.",
            "Una evaluación pendiente de revisión puede subestimar el riesgo. Revisa las fuentes omitidas, parciales o con errores y los límites de procesamiento.",
        ]),
    ];
}
