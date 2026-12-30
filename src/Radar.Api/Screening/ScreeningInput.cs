using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using FvIntegrityAi.Chassis.Errors;
using Radar.Api.Infrastructure.Persistence;
using Radar.Api.Infrastructure.Validation;
using Radar.Contracts;

namespace Radar.Api.Screening;

/// <summary>A validated and normalized screening request.</summary>
public sealed partial record ScreeningInput(
    string Name,
    string NormalizedName,
    SubjectType Type,
    string? Country,
    string? TaxId,
    string? ExternalReference,
    IReadOnlyList<string> Sources,
    string? IdempotencyKey,
    bool Refresh = false,
    string? DocumentType = null,
    string Scope = SearchScope.Recommended)
{
    public const int MaxNameLength = 300;
    public const int MaxTaxIdLength = 30;
    public const int MaxDocumentTypeLength = 20;
    public const int MaxExternalReferenceLength = 200;
    public const int MaxIdempotencyKeyLength = 100;
    public const int MaxSourceCodeLength = 20;

    /// <summary>SHA-256 (hex) of type, country, tax id and normalized name: the identity of the subject within the tenant.</summary>
    public string SubjectKey => Sha256($"{Type}|{Country}|{TaxId}|{NormalizedName}");

    /// <summary>SHA-256 (hex) of the whole normalized request, to tell an idempotent replay from a different request.</summary>
    public string RequestHash => Sha256((Scope == SearchScope.Recommended ? string.Empty : $"{Scope}|") +
        $"{Type}|{Country}|{TaxId}|{Name}|{ExternalReference}|{string.Join(',', Sources)}|{Refresh}{(DocumentType is null ? string.Empty : $"|{DocumentType}")}");

    /// <summary>Validates <paramref name="request"/>; throws a 400 naming every invalid field.</summary>
    public static ScreeningInput From(CreateScreeningRequest? request, string? idempotencyKey)
    {
        if (request?.Subject is not { } subject)
        {
            throw CommonExceptions.InvalidField("subject", "Required: provide the subject's name, type, country and taxId.");
        }

        var errors = new FieldErrors();
        SubjectType type = default;
        if (subject.Type is not { } declaredType || !Enum.IsDefined(declaredType))
        {
            errors.Add("subject.type", "Required: Company or Person.");
        }
        else
        {
            type = declaredType;
        }

        var name = Whitespace().Replace(subject.Name ?? string.Empty, " ").Trim();
        var normalizedName = string.Empty;
        if (name.Length is < 2 or > MaxNameLength)
        {
            errors.Add("subject.name", $"It must be between 2 and {MaxNameLength} characters long.");
        }
        else if (subject.Type is not null && Enum.IsDefined(type))
        {
            normalizedName = NameNormalizer.Normalize(name, type);
            if (normalizedName.Length == 0)
            {
                errors.Add("subject.name", "It has no letters or digits besides the legal form.");
            }
        }

        string? country = null;
        if (!string.IsNullOrWhiteSpace(subject.Country))
        {
            country = CountryResolver.Resolve(subject.Country);
            if (country is null)
            {
                errors.Add("subject.country", "The country is not recognized. Use the ISO code (PE, PER) or the name (for example Peru).");
            }
        }

        var taxId = TaxIds.Normalize(subject.TaxId)?.ToUpperInvariant();
        if (taxId is not null && (taxId.Length > MaxTaxIdLength || !TaxIdText().IsMatch(taxId)))
        {
            errors.Add("subject.taxId", $"It must contain only letters and digits, up to {MaxTaxIdLength}.");
        }

        var documentType = string.IsNullOrWhiteSpace(subject.DocumentType) ? null : subject.DocumentType.Trim().ToUpperInvariant();
        if (documentType is not null && (documentType.Length > MaxDocumentTypeLength || !DocumentTypeText().IsMatch(documentType)))
        {
            errors.Add("subject.documentType", $"It must be a short code (letters, digits and underscores), up to {MaxDocumentTypeLength}, for example RUC or DNI.");
        }

        var externalReference = string.IsNullOrWhiteSpace(request.ExternalReference) ? null : request.ExternalReference.Trim();
        if (externalReference?.Length > MaxExternalReferenceLength)
        {
            errors.Add("externalReference", $"It must be at most {MaxExternalReferenceLength} characters long.");
        }

        var key = string.IsNullOrWhiteSpace(idempotencyKey) ? null : idempotencyKey.Trim();
        if (key?.Length > MaxIdempotencyKeyLength)
        {
            errors.Add("Idempotency-Key", $"It must be at most {MaxIdempotencyKeyLength} characters long.");
        }
        else if (key is not null && !IdempotencyKeyText().IsMatch(key))
        {
            errors.Add("Idempotency-Key", "It may contain only letters, digits, hyphens, underscores, dots and colons; a UUID is recommended.");
        }

        var sources = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var code in request.Sources ?? [])
        {
            var normalized = code?.Trim().ToUpperInvariant();
            if (string.IsNullOrEmpty(normalized) || normalized.Length > MaxSourceCodeLength)
            {
                errors.Add("sources", "Each source must be a catalog code, for example OFAC.");
                continue;
            }

            sources.Add(normalized);
        }

        var scope = request.Scope ?? SearchScope.Recommended;
        if (scope is not (SearchScope.Recommended or SearchScope.Exhaustive or SearchScope.Custom))
        {
            errors.Add("scope", "Expected Recommended, Exhaustive or Custom.");
        }
        else if (scope == SearchScope.Custom && sources.Count == 0)
        {
            errors.Add("sources", "Custom requires at least one source.");
        }
        else if (scope == SearchScope.Exhaustive && sources.Count != 0)
        {
            errors.Add("sources", "Exhaustive uses all enabled sources. Use Custom to select a subset.");
        }

        errors.ThrowIfAny();
        return new ScreeningInput(name, normalizedName, type, country, taxId, externalReference, [.. sources], key, request.Refresh, documentType, scope);
    }

    /// <summary>Keep the real country and omit the local identifier for foreign name-only lookups.</summary>
    public SubjectDescriptor SubjectFor(Guid id, Source source)
    {
        ArgumentNullException.ThrowIfNull(source);
        return new SubjectDescriptor
        {
            Id = id,
            Type = Type,
            Name = Name,
            Country = Country,
            TaxId = SearchScope.ForeignNameOnly(source, Country, Scope) ? null : TaxId,
        };
    }

    private static string Sha256(string value) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value.Normalize(NormalizationForm.FormC))));

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();

    [GeneratedRegex(@"^[A-Za-z0-9_.:\-]+$")]
    private static partial Regex IdempotencyKeyText();

    [GeneratedRegex("^[A-Z0-9_]+$")]
    private static partial Regex DocumentTypeText();

    [GeneratedRegex("^[A-Z0-9]+$")]
    private static partial Regex TaxIdText();
}
