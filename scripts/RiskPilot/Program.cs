using Radar.Api.Domain.Screening;
using Radar.Api.Screening;
using Radar.Contracts;

Console.WriteLine("RADAR | Piloto con datos ficticios | Sin consultas externas");
Console.WriteLine("Caso                   Cobertura   Motor    Propuesta");
Check("Sin hallazgos", 3, 3, false, [], RiskLevel.None, "N1");
Check("Dos fuentes fallidas", 1, 3, false, [], RiskLevel.None, "N2");
Check("Sin fuentes aplicables", 0, 0, false, [], RiskLevel.None, "N2");
Check("Dato sin severidad", 3, 3, false, [null], RiskLevel.None, "N2");
Check("Posible homónimo", 3, 3, true, ["High"], RiskLevel.High, "N2");
Check("Severidades mixtas", 3, 3, false, ["Low", "Medium"], RiskLevel.Medium, "N2");
Check("Alerta parcial", 1, 3, false, ["High"], RiskLevel.High, "N3");
Check("Alerta corroborada", 3, 3, false, ["Low", "High"], RiskLevel.High, "N3");

static void Check(string name, int completed, int applicable, bool ambiguous, string?[] findings,
    RiskLevel expectedRisk, string expectedStage)
{
    var severities = findings.Select(Severities.Normalize).ToArray();
    var risk = RiskLevels.From(severities);
    var partial = applicable == 0 || completed < applicable;
    var missing = severities.Contains(null);
    var stage = ambiguous ? "N2" : risk == RiskLevel.High ? "N3"
        : partial || missing || findings.Length > 0 ? "N2" : "N1";
    var reason = ambiguous ? "Verificar identidad" : stage == "N3" ? "Proponer revisión especializada"
        : missing ? "Validar severidad" : findings.Length > 0 ? "Revisar hallazgo"
        : partial ? "Evaluación inconclusa" : "Sin hallazgos en fuentes consultadas";
    var warning = partial ? " [cobertura insuficiente]" : "";
    Console.WriteLine($"{name,-23} {completed}/{applicable}         {risk,-7}  {stage}  {reason}{warning}");
    if (risk != expectedRisk || stage != expectedStage)
    {
        throw new InvalidOperationException($"{name}: se esperaba {expectedRisk} / {expectedStage}");
    }
}
