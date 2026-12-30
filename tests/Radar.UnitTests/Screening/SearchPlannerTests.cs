using System.Text.Json;
using Radar.Api.Domain.Screening;
using Radar.Api.Infrastructure.Persistence;
using Radar.Api.Screening;
using Radar.Contracts;
using Radar.UnitTests.Support;

namespace Radar.UnitTests.Screening;

public sealed class SearchPlannerTests
{
    private const string AlicorpRuc = "20100055237";

    private static readonly Dictionary<Guid, Guid> NoCache = [];

    [Theory]
    [InlineData(SearchScope.Exhaustive)]
    [InlineData(SearchScope.Custom)]
    public void expanded_scope_relaxes_only_audited_name_sources_and_explains_every_exclusion(string scope)
    {
        static Source National(string code, string country, string types = "Person,Company") => new()
        {
            Id = Guid.NewGuid(), Code = code, Name = code, Country = country, SubjectTypes = types,
            Description = code, Category = "Test",
        };
        var finra = National("FINRA", "US");
        Source[] sources = [finra, National("FBI", "US", "Person"), National("SECOP", "CO"),
            National("FTODELIST", "US", "Company"), CatalogSources.Ofac(), CatalogSources.Sunat()];
        var plan = SearchPlanner.Plan(SubjectType.Company, "PE", "123", sources, NoCache, scope: scope);
        var exclusions = SearchPlanner.NotApplicable(SubjectType.Company, "PE", sources, scope);
        Assert.Equal(["FINRA", "OFAC", "SUNAT"], plan.Select(p => p.Source.Code));
        Assert.Equal(SearchStatus.Skipped, plan[2].Status);
        Assert.Equal(["FBI", "SECOP", "FTODELIST"], exclusions.Select(e => e.Source));
        Assert.Equal(NotApplicableReasons.SubjectTypeNotSupported, exclusions[0].Reason);
        Assert.Equal(SearchStatus.Skipped, Assert.Single(SearchPlanner.Plan(SubjectType.Person, null, null, [finra], NoCache, scope: scope)).Status);
        var input = new ScreeningInput("Empresa Uno", "EMPRESA UNO", SubjectType.Company, "PE", AlicorpRuc, null, [], null, Scope: scope);
        var id = Guid.NewGuid();
        var subject = input.SubjectFor(id, finra);
        Assert.Equal(id, subject.Id);
        Assert.Equal("PE", subject.Country);
        Assert.Null(subject.TaxId);
        Assert.Equal(AlicorpRuc, input.SubjectFor(id, CatalogSources.Sunat()).TaxId);
        finra.Settings = """{"searchField":"document"}""";
        Assert.Empty(SearchPlanner.Plan(SubjectType.Company, "PE", AlicorpRuc, [finra], NoCache, scope: scope));
    }

    [Fact]
    public void plans_the_four_sources_of_demo_a_for_a_peruvian_company_with_ruc()
    {
        var plan = SearchPlanner.Plan(SubjectType.Company, "PE", AlicorpRuc, Sorted(CatalogSources.DemoA()), NoCache);

        Assert.Equal(["AM", "OFAC", "ONU", "SUNAT"], plan.Select(search => search.Source.Code));
        Assert.All(plan, search => Assert.Equal(SearchStatus.Pending, search.Status));
    }

    [Fact]
    public void plans_only_the_three_sources_of_demo_b_for_the_same_subject()
    {
        var plan = SearchPlanner.Plan(SubjectType.Company, "PE", AlicorpRuc, Sorted(CatalogSources.DemoB()), NoCache);

        Assert.Equal(["AM", "OFAC", "ONU"], plan.Select(search => search.Source.Code));
    }

    [Fact]
    public void leaves_out_a_source_that_does_not_support_the_type_of_subject()
    {
        var plan = SearchPlanner.Plan(SubjectType.Person, "PE", "10000000001", CatalogSources.DemoA(), NoCache);

        Assert.DoesNotContain(plan, search => search.Source.Code == "SUNAT");
        Assert.Equal(3, plan.Count);
    }

    [Fact]
    public void skips_a_document_search_without_tax_id_and_keeps_the_others()
    {
        var plan = SearchPlanner.Plan(SubjectType.Company, "PE", null, CatalogSources.DemoA(), NoCache);

        var sunat = Assert.Single(plan, search => search.Source.Code == "SUNAT");
        Assert.Equal(SearchStatus.Skipped, sunat.Status);
        Assert.Equal(SearchErrorCodes.MissingTaxId, sunat.ErrorCode);
        Assert.Equal("SUNAT searches by document and the subject's taxId was not sent.", sunat.ErrorMessage);
        Assert.All(plan.Where(search => search.Source.Code != "SUNAT"), search => Assert.Equal(SearchStatus.Pending, search.Status));
    }

    [Fact]
    public void skips_a_document_search_whose_tax_id_fails_the_checksum()
    {
        var plan = SearchPlanner.Plan(SubjectType.Company, "PE", "20100055238", [CatalogSources.Sunat()], NoCache);

        var sunat = Assert.Single(plan);
        Assert.Equal(SearchStatus.Skipped, sunat.Status);
        Assert.Equal(SearchErrorCodes.InvalidTaxId, sunat.ErrorCode);
    }

    [Fact]
    public void skips_a_national_source_when_the_country_did_not_come()
    {
        var plan = SearchPlanner.Plan(SubjectType.Company, null, AlicorpRuc, [CatalogSources.Sunat(), CatalogSources.Ofac()], NoCache);

        var sunat = Assert.Single(plan, search => search.Source.Code == "SUNAT");
        Assert.Equal(SearchStatus.Skipped, sunat.Status);
        Assert.Equal(SearchErrorCodes.MissingCountry, sunat.ErrorCode);
        Assert.Equal(SearchStatus.Pending, Assert.Single(plan, search => search.Source.Code == "OFAC").Status);
    }

    [Fact]
    public void leaves_out_a_national_source_of_another_country()
    {
        var plan = SearchPlanner.Plan(SubjectType.Company, "CO", "900123456", [CatalogSources.Sunat(), CatalogSources.Ofac()], NoCache);

        Assert.Equal("OFAC", Assert.Single(plan).Source.Code);
    }

    [Fact]
    public void reuses_a_cached_result_instead_of_publishing_the_search()
    {
        var cachedResultId = Guid.NewGuid();

        var plan = SearchPlanner.Plan(
            SubjectType.Company,
            "PE",
            AlicorpRuc,
            [CatalogSources.Ofac(), CatalogSources.Onu()],
            new Dictionary<Guid, Guid> { [CatalogSources.OfacId] = cachedResultId });

        var ofac = Assert.Single(plan, search => search.Source.Code == "OFAC");
        Assert.Equal(SearchStatus.Completed, ofac.Status);
        Assert.Equal(cachedResultId, ofac.CachedResultId);
        Assert.Equal(SearchStatus.Pending, Assert.Single(plan, search => search.Source.Code == "ONU").Status);
    }

    [Theory]
    [InlineData(SubjectType.Company, "PE", "PROCU:CountryMismatch")]
    [InlineData(SubjectType.Person, "PE", "SUNAT:SubjectTypeNotSupported,PROCU:CountryMismatch")]
    [InlineData(SubjectType.Person, "CO", "SUNAT:SubjectTypeNotSupported")]
    [InlineData(SubjectType.Company, "US", "SUNAT:CountryMismatch,PROCU:CountryMismatch")]
    [InlineData(SubjectType.Company, null, "")]
    public void reports_the_sources_that_do_not_apply_with_their_reason(SubjectType type, string? country, string expected)
    {
        var candidates = new[] { CatalogSources.Ofac(), CatalogSources.Sunat(), CatalogSources.Procu() };

        var excluded = SearchPlanner.NotApplicable(type, country, candidates);

        Assert.Equal(expected, string.Join(",", excluded.Select(item => $"{item.Source}:{item.Reason}")));
    }

    [Fact]
    public void every_excluded_source_is_absent_from_the_plan()
    {
        var candidates = new[] { CatalogSources.Ofac(), CatalogSources.Sunat(), CatalogSources.Procu() };

        var plan = SearchPlanner.Plan(SubjectType.Person, "PE", null, candidates, NoCache);
        var excluded = SearchPlanner.NotApplicable(SubjectType.Person, "PE", candidates);

        Assert.Empty(excluded.Select(item => item.Source).Intersect(plan.Select(search => search.Source.Code)));
        Assert.Equal(candidates.Length, plan.Count + excluded.Count);
    }

    [Fact]
    public void t02_a_us_source_is_excluded_for_a_peruvian_company_even_with_a_cached_result()
    {
        var us = new Source
        {
            Id = Guid.NewGuid(),
            Code = "FINRA",
            Name = "FINRA",
            Description = "Test",
            Category = "Regulatory",
            Country = "US",
            SubjectTypes = "Person,Company",
            CacheTtlHours = 24,
        };
        Source[] candidates = [CatalogSources.Ofac(), us];
        var cached = new Dictionary<Guid, Guid> { [us.Id] = Guid.NewGuid() };

        var plan = SearchPlanner.Plan(SubjectType.Company, "PE", null, candidates, cached);
        var exclusions = SearchPlanner.NotApplicable(SubjectType.Company, "PE", candidates);

        Assert.Equal("OFAC", Assert.Single(plan).Source.Code);
        Assert.Equal(new NotApplicableSource("FINRA", NotApplicableReasons.CountryMismatch), Assert.Single(exclusions));
        var domestic = SearchPlanner.Plan(SubjectType.Company, "US", null, candidates, cached);
        Assert.Equal(cached[us.Id], Assert.Single(domestic, s => s.Source.Code == "FINRA").CachedResultId);
    }

    [Theory]
    [InlineData(null, SearchErrorCodes.MissingTaxId)]
    [InlineData("123", SearchErrorCodes.InvalidTaxId)]
    public void t03_document_validation_precedes_cache_reuse(string? taxId, string expected)
    {
        var source = CatalogSources.Sunat();
        var cache = new Dictionary<Guid, Guid> { [source.Id] = Guid.NewGuid() };
        var plan = SearchPlanner.Plan(SubjectType.Company, "PE", taxId, [source, CatalogSources.Ofac()], cache);

        var skipped = Assert.Single(plan, s => s.Source.Code == "SUNAT");
        Assert.Equal(SearchStatus.Skipped, skipped.Status);
        Assert.Equal(expected, skipped.ErrorCode);
        Assert.Null(skipped.CachedResultId);
        Assert.Equal(SearchStatus.Pending, Assert.Single(plan, s => s.Source.Code == "OFAC").Status);
    }

    [Theory]
    [InlineData("lookbackDays", "3650")]
    [InlineData("googleWindowDays", "0")]
    [InlineData("maxArticles", "10")]
    [InlineData("maxClassifications", "0")]
    [InlineData("maxFindings", "2")]
    [InlineData("maxPages", "1")]
    [InlineData("minRelevance", "0.9")]
    [InlineData("fullText", "false")]
    [InlineData("providers", "[\"bing\"]")]
    [InlineData("editions", "[{\"country\":\"PE\"}]")]
    public void t05_changed_news_settings_force_only_news_to_run_again(string field, string value)
    {
        var source = CatalogSources.Am();
        source.Settings = """{"usesRiskTaxonomy":true,"lookbackDays":365}""";
        var taxonomy = SeedTaxonomy.Categories;
        var payload = CachedNews(source.Settings, taxonomy);
        var changed = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(source.Settings)!;
        changed[field] = JsonSerializer.Deserialize<JsonElement>(value);
        source.Settings = JsonSerializer.Serialize(changed);
        var cache = new Dictionary<Guid, Guid> { [source.Id] = Guid.NewGuid(), [CatalogSources.OfacId] = Guid.NewGuid() };

        var plan = SearchPlanner.Plan(SubjectType.Company, "PE", null, [source, CatalogSources.Ofac()], cache, payload, taxonomy);
        Assert.Equal(SearchStatus.Pending, plan[0].Status);
        Assert.Null(plan[0].CachedResultId);
        Assert.Equal(cache[CatalogSources.OfacId], plan[1].CachedResultId);
    }

    [Fact]
    public void t05_compatible_news_survives_the_json_round_trip_but_changed_rules_force_a_new_search()
    {
        var source = CatalogSources.Am();
        source.Settings = """{"usesRiskTaxonomy":true, "editions": [ { "country": "PE" } ], "lookbackDays":365}""";
        var taxonomy = SeedTaxonomy.Categories;
        var payload = CachedNews("""{"lookbackDays":365,"editions":[{"country":"PE"}],"usesRiskTaxonomy":true}""", taxonomy);
        var cache = new Dictionary<Guid, Guid> { [source.Id] = Guid.NewGuid() };
        PlannedSearch Plan(string? candidate, IReadOnlyList<RiskCategoryDescriptor>? rules) =>
            Assert.Single(SearchPlanner.Plan(SubjectType.Company, "PE", null, [source], cache, candidate, rules));

        Assert.Equal(cache[source.Id], Plan(payload, taxonomy).CachedResultId);
        var changed = taxonomy.ToArray();
        changed[0] = changed[0] with { Definition = "Changed rule" };
        Assert.Equal(SearchStatus.Pending, Plan(payload, changed).Status);
        Assert.Equal(SearchStatus.Pending, Plan(payload, null).Status);
        Assert.Equal(SearchStatus.Pending, Plan(null, taxonomy).Status);
        Assert.Equal(SearchStatus.Pending, Plan("{}", taxonomy).Status);
        Assert.Equal(SearchStatus.Pending, Plan("invalid", taxonomy).Status);
        Assert.Equal(SearchStatus.Pending, Plan(CachedNews(source.Settings, taxonomy, partial: true), taxonomy).Status);
        Assert.Equal(SearchStatus.Pending, Plan(CachedNews(source.Settings, taxonomy, limited: true), taxonomy).Status);
    }

    private static string CachedNews(string settings, IReadOnlyList<RiskCategoryDescriptor> taxonomy, bool partial = false, bool limited = false)
    {
        var coverageKey = NewsCoverageKey.Compute(JsonSerializer.Deserialize<JsonElement>(settings), taxonomy);
        return ContractJson.Serialize(new { coverageKey, isPartial = partial, limitReached = limited });
    }

    private static List<Source> Sorted(IEnumerable<Source> sources) => [.. sources.OrderBy(source => source.Code, StringComparer.Ordinal)];

    [Fact]
    public void policy_tracks_selection_subject_and_settings_but_not_order_or_refresh()
    {
        static Source Make(string code) => new()
        {
            Id = Guid.NewGuid(), Code = code, Name = code, Description = code, Category = "Test",
            Country = "INT", SubjectTypes = "Company",
        };
        var input = new ScreeningInput("ACME", "ACME", SubjectType.Company, "PE", null, null, [], null);
        var app = Guid.NewGuid();
        var subject = Guid.NewGuid();
        var a = Make("OFAC");
        var b = Make("AM");
        string Key(ScreeningInput request, params Source[] sources) => ScreeningPolicy.Key(app, subject, request, sources, null);
        var initial = Key(input, a, b);
        Assert.Equal(initial, Key(input with { Refresh = true }, b, a));
        Assert.NotEqual(initial, Key(input, a));
        Assert.NotEqual(initial, Key(input with { Scope = SearchScope.Exhaustive }, a, b));
        Assert.NotEqual(initial, ScreeningPolicy.Key(app, Guid.NewGuid(), input, [a, b], null));
        Assert.NotEqual(initial, ScreeningPolicy.Key(Guid.NewGuid(), subject, input, [a, b], null));
        a.Settings = """{"searchField":"taxId"}""";
        Assert.NotEqual(initial, Key(input, a, b));
    }
}
