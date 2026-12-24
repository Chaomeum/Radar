using System.Globalization;
using System.Text;
using Radar.Contracts;

namespace Radar.Sources.Peru;

/// <summary>Turns the fields read from the SUNAT result page into the payload and the tax status finding.</summary>
public static class SunatResultMapper
{
    /// <summary>Version of the rules that grade the tax status, stored in the finding.</summary>
    public const string ClassifierVersion = "sunat-rules-v1";

    /// <summary>Category 14 of the taxonomy, which covers the sanctions and statuses of regulators such as SUNAT.</summary>
    private const string OtherAdverseCategory = "OtherAdverse";

    public static SunatPayload Map(string ruc, IEnumerable<SunatField> fields, string sourceUrl, DateTimeOffset retrievedAt)
    {
        ArgumentNullException.ThrowIfNull(fields);

        string? legalName = null;
        string? taxpayerType = null;
        string? documentType = null;
        string? tradeName = null;
        DateOnly? registrationDate = null;
        DateOnly? startDate = null;
        string? status = null;
        string? condition = null;
        string? taxAddress = null;
        var foundRuc = ruc;
        var activities = new List<SunatActivity>();
        var registries = new List<string>();
        var otherFields = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var field in fields)
        {
            var values = field.Values.Select(Clean).Where(value => value.Length > 0).ToList();
            var first = values.FirstOrDefault();
            var label = Label(field.Label);
            switch (label)
            {
                case "numero de ruc" when first is not null:
                    var separator = first.IndexOf(" - ", StringComparison.Ordinal);
                    foundRuc = separator > 0 ? first[..separator].Trim() : first;
                    legalName = separator > 0 ? first[(separator + 3)..].Trim() : legalName;
                    break;
                case "tipo contribuyente":
                    taxpayerType = first;
                    break;
                case "tipo de documento":
                    documentType = first;
                    break;
                case "nombre comercial":
                    tradeName = first is null or "-" ? null : first;
                    break;
                case "fecha de inscripcion":
                    registrationDate = Date(first);
                    break;
                case "fecha de inicio de actividades":
                    startDate = Date(first);
                    break;
                case "estado del contribuyente":
                    status = first;
                    break;
                case "condicion del contribuyente":
                    condition = first;
                    break;
                case "domicilio fiscal":
                    taxAddress = first is "-" ? null : first;
                    break;
                case "padrones":
                    registries.AddRange(values.Where(value => !value.Equals("NINGUNO", StringComparison.OrdinalIgnoreCase) && value != "-"));
                    break;
                default:
                    if (label.Contains("actividad", StringComparison.Ordinal) && label.Contains("economica", StringComparison.Ordinal))
                    {
                        activities.AddRange(values.Select(Activity));
                    }
                    else if (values.Count > 0)
                    {
                        otherFields.TryAdd(field.Label.Trim().TrimEnd(':').Trim(), string.Join("; ", values));
                    }

                    break;
            }
        }

        return new SunatPayload
        {
            Found = true,
            Ruc = foundRuc,
            LegalName = legalName,
            TaxpayerType = taxpayerType,
            DocumentType = documentType,
            TradeName = tradeName,
            RegistrationDate = registrationDate,
            StartDate = startDate,
            Status = status,
            Condition = condition,
            TaxAddress = taxAddress,
            Activities = activities,
            Registries = registries,
            OtherFields = otherFields,
            SourceUrl = sourceUrl,
            RetrievedAt = retrievedAt,
        };
    }

    /// <summary>
    /// The tax status as a finding. ACTIVO and HABIDO is informative (no severity, so it does not raise the risk level of
    /// the subject); otherwise it is category 14 (OtherAdverse): High when SUNAT cannot locate the taxpayer (NO HABIDO,
    /// NO HALLADO) or deregistered it (BAJA), Medium when suspended and Low for any other status.
    /// </summary>
    public static FindingMessage ToFinding(SunatPayload payload)
    {
        ArgumentNullException.ThrowIfNull(payload);

        var status = Label(payload.Status ?? string.Empty);
        var condition = Label(payload.Condition ?? string.Empty);
        string? severity = condition.Contains("no habido", StringComparison.Ordinal) || condition.Contains("no hallado", StringComparison.Ordinal) || status.StartsWith("baja", StringComparison.Ordinal)
            ? Severities.High
            : status.StartsWith("suspension", StringComparison.Ordinal) ? Severities.Medium
            : status == "activo" && condition == "habido" ? null
            : Severities.Low;

        return new FindingMessage
        {
            FindingType = FindingTypes.TaxStatus,
            RiskCategory = severity is null ? null : OtherAdverseCategory,
            Severity = severity,
            ClassifierVersion = ClassifierVersion,
            Relevance = 1,
            MatchedName = payload.LegalName,
            MatchedDocument = payload.Ruc,
            Description = $"Status: {payload.Status ?? "–"} – Condition: {payload.Condition ?? "–"}",
            EventDate = payload.StartDate,
            Url = payload.SourceUrl,
        };
    }

    /// <summary><c>Principal - 4100 - CONSTRUCTION OF BUILDINGS</c> → (Principal, 4100, CONSTRUCTION OF BUILDINGS).</summary>
    public static SunatActivity Activity(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        var parts = text.Split(" - ", 3, StringSplitOptions.TrimEntries);
        return parts.Length switch
        {
            3 => new SunatActivity(Clean(parts[0]), parts[1].Length == 0 ? null : parts[1], parts[2]),
            2 when parts[1].All(char.IsAsciiDigit) => new SunatActivity(Clean(parts[0]), parts[1], string.Empty),
            2 => new SunatActivity(Clean(parts[0]), null, parts[1]),
            _ => new SunatActivity("Principal", null, text.Trim()),
        };
    }

    /// <summary>Lowercase, without accents, colons or repeated spaces: a page label such as "Taxpayer status:" becomes "taxpayer status".</summary>
    public static string Label(string label)
    {
        ArgumentNullException.ThrowIfNull(label);

        var builder = new StringBuilder(label.Length);
        foreach (var c in label.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark && c != ':')
            {
                builder.Append(char.ToLowerInvariant(c));
            }
        }

        return Clean(builder.ToString());
    }

    private static string Clean(string text) => string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private static DateOnly? Date(string? text) =>
        DateOnly.TryParseExact(text, "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;
}
