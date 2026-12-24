using Radar.Contracts;
using Radar.Sources.Peru;

namespace Radar.UnitTests.Peru;

public sealed class SunatResultMapperTests
{
    private static readonly DateTimeOffset RetrievedAt = new(2026, 12, 1, 15, 0, 0, TimeSpan.Zero);

    [Fact]
    public void maps_the_fields_of_the_result_page_and_keeps_every_economic_activity()
    {
        SunatField[] fields =
        [
            new("Número de RUC:", ["20100055237 - ALICORP S.A.A."]),
            new("Tipo Contribuyente:", ["SOCIEDAD ANONIMA ABIERTA"]),
            new("Nombre Comercial:", ["-"]),
            new("Fecha de Inscripción:", ["01/06/1993"]),
            new("Fecha de Inicio de Actividades:", ["16/07/1956"]),
            new("Estado del Contribuyente:", ["ACTIVO"]),
            new("Condición del Contribuyente:", ["HABIDO"]),
            new("Domicilio Fiscal:", ["AV.  ARGENTINA NRO. 4793   CARMEN DE LA LEGUA"]),
            new("Actividad(es) Económica(s):", ["Principal - 1079 - ELABORACIÓN DE OTROS PRODUCTOS ALIMENTICIOS", "Secundaria 1 - 2023 - FABRICACIÓN DE JABONES Y DETERGENTES"]),
            new("Padrones:", ["NINGUNO"]),
            new("Sistema Emisión de Comprobante:", ["MANUAL/COMPUTARIZADO"]),
        ];

        var payload = SunatResultMapper.Map("20100055237", fields, "https://e-consultaruc.sunat.gob.pe/", RetrievedAt);

        Assert.True(payload.Found);
        Assert.Equal("20100055237", payload.Ruc);
        Assert.Equal("ALICORP S.A.A.", payload.LegalName);
        Assert.Null(payload.TradeName);
        Assert.Equal(new DateOnly(1993, 6, 1), payload.RegistrationDate);
        Assert.Equal(new DateOnly(1956, 7, 16), payload.StartDate);
        Assert.Equal("ACTIVO", payload.Status);
        Assert.Equal("HABIDO", payload.Condition);
        Assert.Equal("AV. ARGENTINA NRO. 4793 CARMEN DE LA LEGUA", payload.TaxAddress);
        Assert.Equal(
            [
                new SunatActivity("Principal", "1079", "ELABORACIÓN DE OTROS PRODUCTOS ALIMENTICIOS"),
                new SunatActivity("Secundaria 1", "2023", "FABRICACIÓN DE JABONES Y DETERGENTES"),
            ],
            payload.Activities);
        Assert.Empty(payload.Registries);
        Assert.Equal("MANUAL/COMPUTARIZADO", payload.OtherFields["Sistema Emisión de Comprobante"]);
        Assert.Equal(RetrievedAt, payload.RetrievedAt);
    }

    [Theory]
    [InlineData("ACTIVO", "HABIDO", null)]
    [InlineData("ACTIVO", "NO HABIDO", Severities.High)]
    [InlineData("ACTIVO", "NO HALLADO - SE MUDO DE DOMICILIO", Severities.High)]
    [InlineData("BAJA DE OFICIO", "HABIDO", Severities.High)]
    [InlineData("BAJA DEFINITIVA", "HABIDO", Severities.High)]
    [InlineData("SUSPENSIÓN TEMPORAL", "HABIDO", Severities.Medium)]
    [InlineData("ACTIVO", "PENDIENTE", Severities.Low)]
    [InlineData(null, null, Severities.Low)]
    public void grades_the_tax_status(string? status, string? condition, string? severity)
    {
        var finding = SunatResultMapper.ToFinding(new SunatPayload
        {
            Found = true,
            Ruc = "20100055237",
            LegalName = "ALICORP S.A.A.",
            Status = status,
            Condition = condition,
            SourceUrl = "https://e-consultaruc.sunat.gob.pe/",
            RetrievedAt = RetrievedAt,
        });

        Assert.Equal(FindingTypes.TaxStatus, finding.FindingType);
        Assert.Equal(severity, finding.Severity);
        Assert.Equal(severity is null ? null : "OtherAdverse", finding.RiskCategory);
        Assert.Equal(SunatResultMapper.ClassifierVersion, finding.ClassifierVersion);
        Assert.Equal("20100055237", finding.MatchedDocument);
    }

    [Theory]
    [InlineData("Principal - 4100 - CONSTRUCCIÓN DE EDIFICIOS", "Principal", "4100", "CONSTRUCCIÓN DE EDIFICIOS")]
    [InlineData("Secundaria 1 - 74996 - OTRAS ACTIVIDADES EMPRESARIALES", "Secundaria 1", "74996", "OTRAS ACTIVIDADES EMPRESARIALES")]
    [InlineData("Principal - 9609", "Principal", "9609", "")]
    [InlineData("Principal - OTRAS ACTIVIDADES DE SERVICIOS", "Principal", null, "OTRAS ACTIVIDADES DE SERVICIOS")]
    [InlineData(" COMERCIO AL POR MAYOR ", "Principal", null, "COMERCIO AL POR MAYOR")]
    public void reads_the_type_the_isic_code_and_the_description_of_an_activity(string text, string type, string? isicCode, string description)
    {
        Assert.Equal(new SunatActivity(type, isicCode, description), SunatResultMapper.Activity(text));
    }
}
