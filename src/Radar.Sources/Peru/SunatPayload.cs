using System.Text.Json.Serialization;

namespace Radar.Sources.Peru;

/// <summary>Payload of SUNAT RUC lookup (schema v1). Every economic activity is kept, the main one and all the secondary ones.</summary>
public sealed record SunatPayload
{
    public const int SchemaVersion = 1;

    public required bool Found { get; init; }
    public required string Ruc { get; init; }
    [JsonPropertyName("razonSocial")]
    public string? LegalName { get; init; }
    [JsonPropertyName("tipoContribuyente")]
    public string? TaxpayerType { get; init; }
    [JsonPropertyName("tipoDocumento")]
    public string? DocumentType { get; init; }
    [JsonPropertyName("nombreComercial")]
    public string? TradeName { get; init; }
    [JsonPropertyName("fechaInscripcion")]
    public DateOnly? RegistrationDate { get; init; }
    [JsonPropertyName("fechaInicio")]
    public DateOnly? StartDate { get; init; }
    [JsonPropertyName("estado")]
    public string? Status { get; init; }
    [JsonPropertyName("condicion")]
    public string? Condition { get; init; }
    [JsonPropertyName("domicilioFiscal")]
    public string? TaxAddress { get; init; }
    [JsonPropertyName("actividades")]
    public IReadOnlyList<SunatActivity> Activities { get; init; } = [];
    [JsonPropertyName("padrones")]
    public IReadOnlyList<string> Registries { get; init; } = [];

    /// <summary>The other fields of the page, by their label (for example "Sistema Contabilidad", as SUNAT writes it).</summary>
    [JsonPropertyName("otrosCampos")]
    public IReadOnlyDictionary<string, string> OtherFields { get; init; } = new Dictionary<string, string>();

    public required string SourceUrl { get; init; }
    public required DateTimeOffset RetrievedAt { get; init; }
}
