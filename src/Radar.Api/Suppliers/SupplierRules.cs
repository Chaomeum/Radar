using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Radar.Api.Screening;
using Radar.Contracts;

namespace Radar.Api.Suppliers;

/// <summary>The rules of a supplier: the same four parameters as a screening, validated and normalized the same way.</summary>
public static partial class SupplierRules
{
    /// <summary>
    /// The identity of a supplier within its client: SHA-256 (hex) of country and tax id, so a renamed supplier keeps its row; when there is
    /// no tax id, of country, type and normalized name.
    /// </summary>
    public static string Key(SubjectType type, string country, string? taxId, string normalizedName)
    {
        var identity = taxId is null ? $"N|{country}|{type}|{normalizedName}" : $"T|{country}|{taxId}";
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(identity.Normalize(NormalizationForm.FormC))));
    }

    /// <summary>Validates the four parameters, collecting every issue.</summary>
    /// <param name="name">Name of the person or company.</param>
    /// <param name="type">Company or Person (any case).</param>
    /// <param name="country">ISO code (PE, PER) or name of the country, in English or Spanish.</param>
    /// <param name="taxId">Tax id; optional.</param>
    /// <param name="tradeName">Commercial name; optional.</param>
    /// <param name="documentType">Declared document type (RUC, DNI, ...); optional.</param>
    /// <param name="thirdPartyType">Supplier, Customer, Partner or Other (or the Spanish names); optional.</param>
    /// <param name="sector">A code of <see cref="ThirdPartySectors"/> or its Spanish name; optional.</param>
    public static SupplierValidation Validate(string? name, string? type, string? country, string? taxId, string? tradeName = null, string? documentType = null, string? thirdPartyType = null, string? sector = null)
    {
        var issues = new List<SupplierIssue>();

        SubjectType? parsedType = null;
        if (ParseType(type) is { } candidate)
        {
            parsedType = candidate;
        }
        else
        {
            issues.Add(new SupplierIssue("type", SupplierRowCodes.TypeInvalid, "Required: Company or Person (Persona jurídica or Persona natural)."));
        }

        var cleanName = Whitespace().Replace(name ?? string.Empty, " ").Trim();
        var normalizedName = string.Empty;
        if (cleanName.Length is < 2 or > ScreeningInput.MaxNameLength)
        {
            issues.Add(new SupplierIssue("name", SupplierRowCodes.NameInvalid, $"It must be between 2 and {ScreeningInput.MaxNameLength} characters long."));
        }
        else if (parsedType is { } known)
        {
            normalizedName = NameNormalizer.Normalize(cleanName, known);
            if (normalizedName.Length == 0)
            {
                issues.Add(new SupplierIssue("name", SupplierRowCodes.NameInvalid, "It has no letters or digits besides the legal form."));
            }
        }

        var resolvedCountry = string.IsNullOrWhiteSpace(country) ? null : CountryResolver.Resolve(country);
        if (resolvedCountry is null)
        {
            issues.Add(new SupplierIssue("country", SupplierRowCodes.CountryInvalid, "Required: an ISO 3166-1 country code (PE) or the name of the country."));
        }

        var cleanTaxId = TaxIds.Normalize(taxId)?.ToUpperInvariant();
        if (cleanTaxId is not null && (cleanTaxId.Length > ScreeningInput.MaxTaxIdLength || !TaxIdText().IsMatch(cleanTaxId)))
        {
            issues.Add(new SupplierIssue("taxId", SupplierRowCodes.TaxIdInvalid, $"It must contain only letters and digits, up to {ScreeningInput.MaxTaxIdLength}."));
            cleanTaxId = null;
        }

        var cleanTrade = tradeName is null ? null : Whitespace().Replace(tradeName, " ").Trim();
        if (cleanTrade is { Length: > ScreeningInput.MaxNameLength })
        {
            issues.Add(new SupplierIssue("tradeName", SupplierRowCodes.TradeNameInvalid, $"It must have at most {ScreeningInput.MaxNameLength} characters."));
        }

        string? document = null;
        if (!string.IsNullOrWhiteSpace(documentType) && (document = ThirdPartyDocumentTypes.Parse(documentType)) is null)
        {
            issues.Add(new SupplierIssue("documentType", SupplierRowCodes.DocumentTypeInvalid, $"Only letters, digits and underscore, up to {ThirdPartyDocumentTypes.MaxLength} characters (RUC, DNI, ...)."));
        }

        string? kind = null;
        if (!string.IsNullOrWhiteSpace(thirdPartyType) && (kind = ThirdPartyTypes.Parse(thirdPartyType)) is null)
        {
            issues.Add(new SupplierIssue("thirdPartyType", SupplierRowCodes.ThirdPartyTypeInvalid, $"It must be one of: {string.Join(", ", ThirdPartyTypes.All)}."));
        }

        string? sectorCode = null;
        if (!string.IsNullOrWhiteSpace(sector) && (sectorCode = ThirdPartySectors.Parse(sector)) is null)
        {
            issues.Add(new SupplierIssue("sector", SupplierRowCodes.SectorInvalid, $"It must be one of: {string.Join(", ", ThirdPartySectors.All)}."));
        }

        if (issues.Count > 0)
        {
            return new SupplierValidation(null, issues);
        }

        var inventory = new SupplierInventory(string.IsNullOrEmpty(cleanTrade) ? null : cleanTrade, document, kind, sectorCode);
        var input = new SupplierInput(cleanName, normalizedName, parsedType!.Value, resolvedCountry!, cleanTaxId, Key(parsedType.Value, resolvedCountry!, cleanTaxId, normalizedName), inventory);
        return new SupplierValidation(input, []);
    }

    /// <summary>Reads the type of a supplier: Company or Person, or their Spanish names, in any case.</summary>
    /// <param name="value">What the caller sent.</param>
    /// <returns>The type, or <see langword="null"/> when the value is not one of them.</returns>
    public static SubjectType? ParseType(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        "company" or "empresa" or "persona jurídica" or "persona juridica" or "persona_juridica" => SubjectType.Company,
        "person" or "persona" or "persona natural" or "persona_natural" => SubjectType.Person,
        _ => null,
    };

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();

    [GeneratedRegex("^[A-Z0-9]+$")]
    private static partial Regex TaxIdText();
}
