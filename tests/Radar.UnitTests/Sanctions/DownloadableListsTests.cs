using Radar.Sources.Sanctions;

namespace Radar.UnitTests.Sanctions;

public sealed class DownloadableListsTests
{
    [Fact]
    public void the_state_department_table_gives_one_entity_per_row_with_its_aliases()
    {
        const string html = """
            <table><tr><th>Date Implemented</th><th>Name</th></tr>
            <tr><td>November 16, 2026</td><td>Los Lorenzanas aka Las Lorenzas; LL</td></tr>
            <tr><td>May 1, 2020</td><td>Hamas</td></tr></table>
            <table><tr><th>Date Removed</th><th>Name</th><th>Date Originally Listed</th></tr>
            <tr><td>July 1, 2019</td><td>Old Group</td><td>June 1, 2001</td></tr></table>
            """;

        var designated = HtmlTableListScraper.ParseTable(html, "FTO", "https://state.example", 0, 1, 0);
        var delisted = HtmlTableListScraper.ParseTable(html, "FTODELIST", "https://state.example", 1, 1, 0);

        Assert.Equal(2, designated.Count);
        var first = designated.First();
        Assert.Equal("Los Lorenzanas", first.PrimaryName);
        Assert.Equal(["Las Lorenzas", "LL"], first.Aliases);
        Assert.Equal(new DateOnly(2026, 11, 16), first.ListedOn);
        Assert.Equal("Old Group", Assert.Single(delisted).PrimaryName);
    }

    [Fact]
    public void the_ofac_slice_keeps_only_the_requested_programmes()
    {
        var entries = new[]
        {
            Entry("1", "Terror Org", "SDGT"),
            Entry("2", "Cartel Org", "SDNTK"),
            Entry("3", "State Org", "FTO", "SDGT"),
        };

        var kept = OfacProgramScraper.FilterByPrograms(entries, ["SDGT"]);

        Assert.Equal(["1", "3"], kept.Select(entry => entry.EntryId));
    }

    [Fact]
    public void the_world_bank_json_gives_firms_and_individuals_with_the_debarment_dates()
    {
        const string json = """
            {"response":{"ZPROCSUPP":[
              {"SUPP_ID":306951,"SUPP_NAME":"ACME CONSTRUCTION","SUPP_TYPE_CODE":"F","COUNTRY_NAME":"Peru","DEBAR_FROM_DATE":"2014-05-28","DEBAR_TO_DATE":"2999-12-31","DEBAR_REASON":"Procurement Guidelines, 1.14(a)(ii)","SUPP_ELIG_STAT":"DEBARRED"},
              {"SUPP_ID":1,"SUPP_NAME":"Juan Perez","SUPP_TYPE_CODE":"I","COUNTRY_NAME":"Peru","DEBAR_FROM_DATE":null}
            ]}}
            """;

        var entries = WorldBankDebarredScraper.ParseEntries(json).ToList();

        Assert.Equal(2, entries.Count);
        Assert.Equal(SanctionsEntryKind.Entity, entries[0].Kind);
        Assert.Equal(new DateOnly(2014, 5, 28), entries[0].ListedOn);
        Assert.Contains("DEBARRED", entries[0].Remarks, StringComparison.Ordinal);
        Assert.Equal(SanctionsEntryKind.Individual, entries[1].Kind);
        Assert.Null(entries[1].ListedOn);
    }

    [Fact]
    public void the_sec_feed_names_every_party_of_the_title_and_the_fcpa_filter_keeps_only_its_releases()
    {
        const string xml = """
            <rss version="2.0"><channel>
              <item><title>Nathan Fuller; Acme Holdings Inc., and Maria Soto</title><link>https://sec.example/1</link><pubDate>Mon, 01 Dec 2025 10:00:00 GMT</pubDate><description>Insider trading.</description></item>
              <item><title>Globex Corp.</title><link>https://sec.example/2</link><description>Violations of the Foreign Corrupt Practices Act.</description></item>
            </channel></rss>
            """;

        var all = SecEnforcementScraper.ParseFeed(xml, "SECENF").ToList();
        var fcpa = SecEnforcementScraper.ParseFeed(xml, "FCPA", "Foreign Corrupt Practices").ToList();

        Assert.Equal(["Nathan Fuller", "Acme Holdings Inc", "Maria Soto", "Globex Corp"], all.Select(entry => entry.PrimaryName));
        Assert.Equal(SanctionsEntryKind.Entity, all[1].Kind);
        Assert.Equal(SanctionsEntryKind.Individual, all[0].Kind);
        Assert.Equal("Globex Corp", Assert.Single(fcpa).PrimaryName);
        Assert.Equal("FCPA", fcpa[0].ListCode);
    }

    [Fact]
    public void the_finra_response_keeps_the_disclosure_flag_of_firms_and_individuals()
    {
        const string firms = """{"hits":{"hits":[{"_source":{"firm_name":"ACME SECURITIES","firm_source_id":"361","firm_disclosure_fl":"Y"}},{"_source":{"firm_name":"CLEAN LLC","firm_source_id":"2","firm_disclosure_fl":"N"}}]}}""";
        const string people = """{"hits":{"hits":[{"_source":{"ind_firstname":"JUAN","ind_lastname":"PEREZ","ind_source_id":"9","ind_bc_disclosure_fl":"Y"}}]}}""";

        var firmHits = FinraScraper.Parse(firms, individuals: false);
        var personHits = FinraScraper.Parse(people, individuals: true);

        Assert.Equal([true, false], firmHits.Select(hit => hit.HasDisclosures));
        Assert.Equal(("JUAN PEREZ", "9", true), personHits.Single());
    }

    [Theory]
    [InlineData("IR", "High-risk jurisdictions subject to a call for action")]
    [InlineData("ve", "Jurisdictions under increased monitoring")]
    [InlineData("PE", null)]
    [InlineData(null, null)]
    public void the_fatf_lists_are_matched_by_country_code(string? country, string? expected)
    {
        Assert.Equal(expected, FatfScraper.Classify(country, ["IR", "KP"], ["VE", "VN"]));
    }

    [Fact]
    public void the_pcaob_page_publishes_the_search_index_and_the_response_gives_the_orders()
    {
        const string page = """<div data-index-name="pcaob.20260515.140735.all-data-types" data-x="hawksearch" data-guid="e962e95324cb46ef8955c0b09a3904b9"></div>""";
        const string json = """
            {"Results":[{"Document":{"title":["Acme Audit LLP"],"description":["Settled order."],"effectivedate":["2025-03-04T00:00:00Z"],
            "enforcementorderdocument":["{\"mediaUrl\":\"/files/order.pdf\"}"]}},{"Document":{"description":["no title"]}}]}
            """;

        var (index, guid) = PcaobScraper.ReadIndex(page);
        var order = Assert.Single(PcaobScraper.Parse(json));

        Assert.Equal("pcaob.20260515.140735.all-data-types", index);
        Assert.Equal("e962e95324cb46ef8955c0b09a3904b9", guid);
        Assert.Equal("Acme Audit LLP", order.Title);
        Assert.Equal(new DateOnly(2025, 3, 4), order.EffectiveDate);
        Assert.Contains("order.pdf", order.DocumentUrl, StringComparison.Ordinal);
    }

    [Fact]
    public void the_panama_compra_service_gives_one_entity_per_contractor_with_its_legal_name_as_alias()
    {
        const string json = """
            {"listNews":[{"nameComercial":"ACME PANAMA","razonSocial":"Acme Panama S.A.","institution":"MINSA","title":"Multa","date":"2025-01-02","representanteLegal":"Ana Ruiz"},
            {"nameComercial":null,"razonSocial":null}]}
            """;

        var entry = Assert.Single(PanamaCompraScraper.ParseEntries(json, "PANAMULTA"));

        Assert.Equal("ACME PANAMA", entry.PrimaryName);
        Assert.Equal(["Acme Panama S.A."], entry.Aliases);
        Assert.Contains("Ana Ruiz", entry.Remarks, StringComparison.Ordinal);
    }

    [Fact]
    public void the_bolivian_gazette_results_give_title_date_summary_and_link()
    {
        const string html = """
            <div class="card-body"><p>Fecha de Publicación: 1982-09-30</p><h6><b> Decreto Supremo N° 19153 </b></h6>
            <div class="contentpaneopen"><p>negocie con la Empresa Constructora "Norberto Odebrecht S.A."</p></div></div>
            <div class="card-footer"><a href="/normas/verGratis_gob/16662">Ver Norma</a></div>
            """;

        var norm = Assert.Single(GacetaBoliviaScraper.Parse(html, "https://gaceta.example"));

        Assert.Equal("Decreto Supremo N° 19153", norm.Title);
        Assert.Equal(new DateOnly(1982, 9, 30), norm.PublishedOn);
        Assert.Contains("Odebrecht", norm.Summary, StringComparison.Ordinal);
        Assert.EndsWith("/normas/verGratis_gob/16662", norm.Url, StringComparison.Ordinal);
    }

    [Fact]
    public void the_vendata_workbook_gives_people_and_companies_from_its_two_sheets()
    {
        var workbook = Radar.TestSupport.XlsxBuilder.BuildSheets(
        [
            ("Sancionados", [["ID", "Fecha", "Nombre"], ["1", "45000", "Juan Perez", "Ministro", "Civil", "VE", "1", "EE. UU.", "Corrupcion", "", "https://src.example/1"]]),
            ("Empresas sancionadas", [["Nro", "Fecha", "Empresa"], ["1", "45000", "Acme CA", "Caracas", "UE", "Evasion", "", "https://src.example/2"]]),
        ]);

        var entries = VendataScraper.ParseWorkbook(workbook, "https://vendata.example").ToList();

        Assert.Equal(["Juan Perez", "Acme CA"], entries.Select(entry => entry.PrimaryName));
        Assert.Equal([SanctionsEntryKind.Individual, SanctionsEntryKind.Entity], entries.Select(entry => entry.Kind));
        Assert.Equal("https://src.example/2", entries[1].DetailsUrl);
        Assert.NotNull(entries[0].ListedOn);
    }

    private static SanctionsEntry Entry(string id, string name, params string[] programs) => new()
    {
        ListCode = "OFAC",
        EntryId = id,
        PrimaryName = name,
        Kind = SanctionsEntryKind.Entity,
        Programs = programs,
    };
}
