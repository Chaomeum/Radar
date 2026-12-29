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

    [Fact]
    public void t05_planner_reuses_the_supplied_result_id_across_different_news_windows()
    {
        var source = CatalogSources.Am();
        source.CacheTtlHours = 72;
        var cache = new Dictionary<Guid, Guid> { [source.Id] = Guid.NewGuid() };
        source.Settings = """{"lookbackDays":3650}""";
        var first = Assert.Single(SearchPlanner.Plan(SubjectType.Company, "PE", null, [source], cache));
        source.Settings = """{"lookbackDays":365}""";
        var next = Assert.Single(SearchPlanner.Plan(SubjectType.Company, "PE", null, [source], cache));

        Assert.Equal(cache[source.Id], first.CachedResultId);
        Assert.Equal(first.CachedResultId, next.CachedResultId);
        Assert.Equal(SearchStatus.Completed, next.Status);
        var fresh = Assert.Single(SearchPlanner.Plan(SubjectType.Company, "PE", null, [source], NoCache));
        Assert.Equal(SearchStatus.Pending, fresh.Status);
    }

    private static List<Source> Sorted(IEnumerable<Source> sources) => [.. sources.OrderBy(source => source.Code, StringComparer.Ordinal)];
}
