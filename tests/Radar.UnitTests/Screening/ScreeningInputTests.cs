using FvIntegrityAi.Chassis.Errors;
using Radar.Api.Infrastructure.Validation;
using Radar.Api.Screening;
using Radar.Contracts;

namespace Radar.UnitTests.Screening;

public sealed class ScreeningInputTests
{
    [Fact]
    public void scope_changes_idempotency_without_changing_the_subject_or_legacy_requests()
    {
        var request = Request("Empresa Uno", SubjectType.Company, "PE");
        var original = ScreeningInput.From(request, null);
        var expanded = ScreeningInput.From(request with { Scope = SearchScope.Exhaustive }, null);
        Assert.Equal(original.RequestHash, ScreeningInput.From(request with { Scope = SearchScope.Recommended }, null).RequestHash);
        Assert.NotEqual(original.RequestHash, expanded.RequestHash);
        Assert.Equal(original.SubjectKey, expanded.SubjectKey);
        var subset = request with { Sources = ["FINRA"] };
        Assert.NotEqual(ScreeningInput.From(subset, null).RequestHash,
            ScreeningInput.From(subset with { Scope = SearchScope.Custom }, null).RequestHash);
        Assert.Throws<FieldValidationException>(() => ScreeningInput.From(request with { Scope = SearchScope.Custom }, null));
        Assert.Throws<FieldValidationException>(() => ScreeningInput.From(subset with { Scope = SearchScope.Exhaustive }, null));
        Assert.Throws<FieldValidationException>(() => ScreeningInput.From(request with { Scope = "Other" }, null));
    }

    [Fact]
    public void normalizes_the_minimum_input()
    {
        var input = ScreeningInput.From(
            Request("  ALICORP   S.A.A. ", SubjectType.Company, " pe ", "201-0005-5237", sources: [" ofac ", "AM", "ofac"], externalReference: " exp-1 "),
            " key-1 ");

        Assert.Equal("ALICORP S.A.A.", input.Name);
        Assert.Equal("ALICORP", input.NormalizedName);
        Assert.Equal("PE", input.Country);
        Assert.Equal("20100055237", input.TaxId);
        Assert.Equal("exp-1", input.ExternalReference);
        Assert.Equal("key-1", input.IdempotencyKey);
        Assert.Equal(["AM", "OFAC"], input.Sources);
    }

    [Fact]
    public void country_and_tax_id_are_optional()
    {
        var input = ScreeningInput.From(Request("Nicolás Maduro Moros", SubjectType.Person, country: " ", taxId: null), null);

        Assert.Null(input.Country);
        Assert.Null(input.TaxId);
        Assert.Null(input.IdempotencyKey);
        Assert.Empty(input.Sources);
    }

    [Fact]
    public void the_subject_key_ignores_the_legal_form_and_the_request_hash_does_not()
    {
        var sac = ScreeningInput.From(Request("Constructora Andina S.A.C.", SubjectType.Company, "PE", "20100055237"), null);
        var plain = ScreeningInput.From(Request("CONSTRUCTORA ANDINA", SubjectType.Company, "PE", "20100055237"), null);
        var otherSources = ScreeningInput.From(Request("Constructora Andina S.A.C.", SubjectType.Company, "PE", "20100055237", sources: ["OFAC"]), null);

        Assert.Equal(sac.SubjectKey, plain.SubjectKey);
        Assert.NotEqual(sac.RequestHash, plain.RequestHash);
        Assert.NotEqual(sac.RequestHash, otherSources.RequestHash);
        Assert.Matches("^[0-9a-f]{64}$", sac.SubjectKey);
    }

    [Fact]
    public void refresh_is_part_of_the_request_hash_but_not_of_the_subject()
    {
        var normal = ScreeningInput.From(Request("Alicorp", SubjectType.Company, "PE"), null);
        var refreshed = ScreeningInput.From(Request("Alicorp", SubjectType.Company, "PE") with { Refresh = true }, null);

        Assert.False(normal.Refresh);
        Assert.True(refreshed.Refresh);
        Assert.Equal(normal.SubjectKey, refreshed.SubjectKey);
        Assert.NotEqual(normal.RequestHash, refreshed.RequestHash);
    }

    [Fact]
    public void the_document_type_is_normalized_and_does_not_change_the_subject_key()
    {
        var typed = ScreeningInput.From(Request("Alicorp", SubjectType.Company, "PE", "20100055237", documentType: " ruc "), null);
        var plain = ScreeningInput.From(Request("Alicorp", SubjectType.Company, "PE", "20100055237"), null);

        Assert.Equal("RUC", typed.DocumentType);
        Assert.Null(plain.DocumentType);
        Assert.Equal(plain.SubjectKey, typed.SubjectKey);
    }

    [Fact]
    public void a_request_without_document_type_keeps_the_hash_it_had_before_the_field_existed()
    {
        var plain = ScreeningInput.From(Request("Alicorp", SubjectType.Company, "PE", "20100055237"), null);
        var typed = ScreeningInput.From(Request("Alicorp", SubjectType.Company, "PE", "20100055237", documentType: "RUC"), null);

        Assert.NotEqual(plain.RequestHash, typed.RequestHash);
        Assert.Equal(plain.RequestHash, ScreeningInput.From(Request("Alicorp", SubjectType.Company, "PE", "20100055237", documentType: " "), null).RequestHash);
    }

    [Theory]
    [InlineData("DNI card")]
    [InlineData("C#")]
    [InlineData("ABCDEFGHIJKLMNOPQRSTU")]
    public void rejects_a_document_type_that_is_not_a_short_code(string documentType)
    {
        var exception = Assert.Throws<FieldValidationException>(() => ScreeningInput.From(Request("Alicorp", SubjectType.Company, documentType: documentType), null));

        Assert.Equal(["subject.documentType"], exception.Errors.Keys);
    }

    [Fact]
    public void reports_every_invalid_field_at_once()
    {
        var request = Request(" A ", (SubjectType)42, "Atlantida", "2010#0055237", externalReference: new string('x', ScreeningInput.MaxExternalReferenceLength + 1));

        var exception = Assert.Throws<FieldValidationException>(() => ScreeningInput.From(request, "bad key!"));

        Assert.Equal(CommonError.InvalidField, exception.Error);
        Assert.Equal(
            ["Idempotency-Key", "externalReference", "subject.country", "subject.name", "subject.taxId", "subject.type"],
            exception.Errors.Keys.Order(StringComparer.Ordinal));
    }

    [Theory]
    [InlineData("0b9f7a52-1c3e-4d0e-9d3a-5f0f1c8c2a11")]
    [InlineData("case_123.retry:2")]
    public void accepts_a_uuid_or_a_simple_idempotency_key(string key)
    {
        Assert.Equal(key, ScreeningInput.From(Request("Alicorp", SubjectType.Company), key).IdempotencyKey);
    }

    [Theory]
    [InlineData("has space")]
    [InlineData("ñandú")]
    [InlineData("a/b")]
    public void rejects_an_idempotency_key_with_other_characters(string key)
    {
        var exception = Assert.Throws<FieldValidationException>(() => ScreeningInput.From(Request("Alicorp", SubjectType.Company), key));

        Assert.Equal(["Idempotency-Key"], exception.Errors.Keys);
    }

    [Theory]
    [MemberData(nameof(InvalidRequests))]
    public void names_the_invalid_field(CreateScreeningRequest? request, string? idempotencyKey, string field)
    {
        var exception = Assert.ThrowsAny<DomainException>(() => ScreeningInput.From(request, idempotencyKey));

        Assert.Equal(CommonError.InvalidField, exception.Error);
        Assert.StartsWith($"Invalid '{field}'", exception.Message, StringComparison.Ordinal);
    }

    public static TheoryData<CreateScreeningRequest?, string?, string> InvalidRequests() => new()
    {
        { null, null, "subject" },
        { new CreateScreeningRequest(), null, "subject" },
        { Request("Alicorp", type: null), null, "subject.type" },
        { Request("Alicorp", (SubjectType)42), null, "subject.type" },
        { Request(" A ", SubjectType.Company), null, "subject.name" },
        { Request(new string('A', ScreeningInput.MaxNameLength + 1), SubjectType.Company), null, "subject.name" },
        { Request("- -", SubjectType.Company), null, "subject.name" },
        { Request("Alicorp", SubjectType.Company, "Atlantida"), null, "subject.country" },
        { Request("Alicorp", SubjectType.Company, "PE", "2010#0055237"), null, "subject.taxId" },
        { Request("Alicorp", SubjectType.Company, "PE", new string('1', ScreeningInput.MaxTaxIdLength + 1)), null, "subject.taxId" },
        { Request("Alicorp", SubjectType.Company, externalReference: new string('x', ScreeningInput.MaxExternalReferenceLength + 1)), null, "externalReference" },
        { Request("Alicorp", SubjectType.Company), new string('k', ScreeningInput.MaxIdempotencyKeyLength + 1), "Idempotency-Key" },
        { Request("Alicorp", SubjectType.Company, sources: ["OFAC", " "]), null, "sources" },
        { Request("Alicorp", SubjectType.Company, sources: [new string('X', ScreeningInput.MaxSourceCodeLength + 1)]), null, "sources" },
    };

    private static CreateScreeningRequest Request(
        string? name,
        SubjectType? type,
        string? country = null,
        string? taxId = null,
        IReadOnlyList<string>? sources = null,
        string? externalReference = null,
        string? documentType = null) => new()
        {
            ExternalReference = externalReference,
            Sources = sources,
            Subject = new ScreeningSubjectInput { Name = name, Type = type, Country = country, TaxId = taxId, DocumentType = documentType },
        };
}
